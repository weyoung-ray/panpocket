package main

import (
	"bufio"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/http"
	"os"
	"path/filepath"
	"regexp"
	"strconv"
	"strings"
	"sync"
	"sync/atomic"
	"time"
)

// Keep 1.2 and 1.3 on-disk offsets. A request may cover several adjacent blocks.
const block int64 = 4 << 20

type mark struct {
	Key string
	Off []int64
}
type tune struct {
	Threads, Span int
	Limit         int64
	Smart         bool
}
type verifyReader struct {
	last time.Time
	ctx  context.Context
	r    io.Reader
}

func (v *verifyReader) Read(b []byte) (int, error) {
	if v.ctx.Err() != nil {
		return 0, v.ctx.Err()
	}
	if v.last.IsZero() {
		v.last = time.Now()
	} else if time.Since(v.last) > 20*time.Second {
		v.last = time.Now()
		send(M{"kind": "phase", "text": "驗證檔案"})
	}
	return v.r.Read(b)
}

var mdPattern = regexp.MustCompile("^[a-fA-F0-9]{32}$")

func validHash(s string) bool { return mdPattern.MatchString(s) }
func readControls(in *bufio.Reader, ch chan tune, stop func()) {
	defer stop()
	for {
		data, e := in.ReadString('\n')
		if e != nil || strings.TrimSpace(data) == "pause" {
			return
		}
		var t tune
		if json.Unmarshal([]byte(data), &t) != nil || t.Threads < 1 {
			continue
		}
		select {
		case <-ch:
		default:
		}
		ch <- t
	}
}
func (t tune) norm() tune {
	if t.Threads < 1 {
		t.Threads = 6
	}
	t.Threads = min(16, t.Threads)
	if t.Span != 2 && t.Span != 4 {
		t.Span = 1
	}
	t.Limit = max(int64(0), t.Limit)
	return t
}

// Per-file leaky bucket. Updating a limit wakes all readers waiting on the old value.
type limiter struct {
	mu     sync.Mutex
	rate   int64
	next   time.Time
	change chan struct{}
}

func (l *limiter) set(rate int64) {
	l.mu.Lock()
	defer l.mu.Unlock()
	if rate == l.rate && l.change != nil {
		return
	}
	if l.change != nil {
		close(l.change)
	}
	l.rate = rate
	l.next = time.Now()
	l.change = make(chan struct{})
}
func (l *limiter) wait(ctx context.Context, size int) error {
	for {
		l.mu.Lock()
		if l.rate == 0 {
			l.mu.Unlock()
			return ctx.Err()
		}
		now := time.Now()
		if now.After(l.next) {
			l.next = now
		}
		delay := l.next.Sub(now)
		l.next = l.next.Add(time.Second * time.Duration(size) / time.Duration(l.rate))
		event := l.change
		l.mu.Unlock()
		if delay <= 0 {
			return ctx.Err()
		}
		timer := time.NewTimer(delay)
		select {
		case <-ctx.Done():
			timer.Stop()
			return ctx.Err()
		case <-event:
			timer.Stop()
		case <-timer.C:
			return nil
		}
	}
}

type node struct {
	url           string
	rate          float64
	active, tries int
	cool          time.Time
}

func chooseNode(pool []node) int {
	best := -1
	var score float64
	for i, n := range pool {
		if time.Now().Before(n.cool) {
			continue
		}
		if n.tries == 0 {
			return i
		}
		v := n.rate / (1 + .16*float64(n.active))
		if best < 0 || v > score || v == score && n.active < pool[best].active {
			score = v
			best = i
		}
	}
	if best < 0 {
		best = 0
		for i := range pool {
			if pool[i].cool.Before(pool[best].cool) {
				best = i
			}
		}
	}
	return best
}

type chunk struct {
	a, b  int
	tries int
}
type flight struct {
	chunk
	idx            int
	start          time.Time
	first, last, n atomic.Int64
	cancel         context.CancelFunc
	retired        bool
	slow           bool
}
type finished struct {
	f   *flight
	err error
}

func sameSource(x, y string, allow bool) bool {
	if x == y {
		return true
	}
	a, b := strings.Split(x, ":"), strings.Split(y, ":")
	return allow && len(a) == 3 && len(b) == 3 && a[1] == b[1] && validHash(a[2]) && strings.EqualFold(a[2], b[2])
}
func target(t tune, cur int, rate, prev float64, fail bool) int {
	if !t.Smart {
		return t.Threads
	}
	if fail {
		return max(1, cur-2)
	}
	if prev > 0 && rate < prev*.82 {
		return max(2, cur-1)
	}
	if prev > 0 && rate < prev*1.025 {
		return cur
	}
	return min(t.Threads, cur+2)
}
func download(parent context.Context, q req, c *http.Client, u string) error {
	ctx, cancel := context.WithCancel(parent)
	defer cancel()
	if q.Size < 0 || q.Size > 4000000*block {
		return errors.New("檔案大小異常")
	}
	n := int((q.Size + block - 1) / block)
	part, state := q.Dest+".partial", q.Dest+".ppstate"
	if os.MkdirAll(filepath.Dir(part), 0700) != nil {
		return errors.New("無法建立下載資料夾")
	}
	m := mark{q.Key, make([]int64, n)}
	var old bool
	if info, err := os.Lstat(state); err == nil && (!info.Mode().IsRegular() || info.Size() > 64<<20) {
		return errors.New("續傳紀錄無效，請重新分析")
	}
	if _, err := os.Lstat(q.Dest); !os.IsNotExist(err) {
		return errors.New("目標已存在，未覆蓋")
	}
	if raw, e := os.ReadFile(state); e == nil {
		var prev mark
		if json.Unmarshal(raw, &prev) == nil && sameSource(prev.Key, q.Key, q.Adopt) && len(prev.Off) == n {
			if st, err := os.Lstat(part); err == nil && st.Mode().IsRegular() && st.Size() == q.Size {
				old = true
				m.Off = prev.Off
			}
		}
		if !old && q.CloudID != "" {
			return errors.New("續傳來源或紀錄不符，保留原檔，請重新選取")
		}
	} else if !os.IsNotExist(e) {
		return errors.New("無法讀取續傳紀錄")
	}
	var total atomic.Int64
	var queue []chunk
	for i, v := range m.Off {
		length := min(block, q.Size-int64(i)*block)
		if v < 0 || v > length {
			return errors.New("續傳紀錄異常")
		}
		total.Add(v)
		if v < length {
			queue = append(queue, chunk{i, i, 0})
		}
	}
	if q.Adopt && !old {
		return errors.New("續傳紀錄已遺失，請重新分析")
	}
	flags := os.O_RDWR
	if !old {
		flags |= os.O_CREATE | os.O_EXCL
		if q.CloudID == "" {
			flags = os.O_CREATE | os.O_RDWR
		}
	}
	f, e := os.OpenFile(part, flags, 0600)
	if e != nil {
		return errors.New("無法建立暫存檔或已有同名檔，請重新分析")
	}
	defer f.Close()
	if !old && f.Truncate(q.Size) != nil {
		return errors.New("硬碟空間不足")
	}
	var mu sync.Mutex
	save := func() error {
		mu.Lock()
		data, _ := json.Marshal(m)
		mu.Unlock()
		if f.Sync() != nil {
			return errors.New("寫入硬碟失敗")
		}
		tmp, err := os.CreateTemp(filepath.Dir(state), ".pocket-*.tmp")
		if err != nil {
			return errors.New("無法建立續傳紀錄")
		}
		defer os.Remove(tmp.Name())
		_, err = tmp.Write(data)
		if tmp.Close() != nil || err != nil || os.Rename(tmp.Name(), state) != nil {
			return errors.New("無法儲存續傳紀錄")
		}
		return nil
	}
	if err := save(); err != nil {
		return err
	}
	if len(queue) == 0 {
		return nil
	}
	opts := tune{q.Threads, q.Span, q.Limit, q.Smart}.norm()
	cur := opts.Threads
	if opts.Smart {
		cur = min(8, cur)
	}
	var lim limiter
	lim.set(opts.Limit)
	pool := []node{}
	for _, s := range q.Feeds {
		pool = append(pool, node{url: s})
	}
	if len(pool) == 0 {
		pool = append(pool, node{url: u})
	}
	active := map[*flight]bool{}
	done := make(chan finished, 32)
	read := func(work context.Context, t *flight, url string) error {
		i := t.a
		mu.Lock()
		for i <= t.b && m.Off[i] == min(block, q.Size-int64(i)*block) {
			i++
		}
		if i > t.b {
			mu.Unlock()
			return nil
		}
		begin := int64(i)*block + m.Off[i]
		mu.Unlock()
		end := min(q.Size, int64(t.b+1)*block) - 1
		h, err := http.NewRequestWithContext(work, "GET", url, nil)
		if err != nil {
			return errors.New("下載網址無效")
		}
		h.Header.Set("Range", fmt.Sprintf("bytes=%d-%d", begin, end))
		h.Header.Set("User-Agent", ua())
		if q.Op == "direct" {
			h.Header.Set("Referer", "https://pan.baidu.com/")
		}
		h.Header.Set("Accept-Encoding", "identity")
		r, err := c.Do(h)
		if err != nil {
			return errors.New("連線中斷")
		}
		defer r.Body.Close()
		if r.StatusCode == 206 {
			if r.Header.Get("Content-Range") != fmt.Sprintf("bytes %d-%d/%d", begin, end, q.Size) {
				return errors.New("下載區段不符")
			}
		} else if r.StatusCode != 200 || begin != 0 || end != q.Size-1 {
			return errors.New("下載 HTTP " + strconv.Itoa(r.StatusCode) + "（伺服器未提供指定區段）")
		}
		if r.ContentLength >= 0 && r.ContentLength != end-begin+1 || strings.Contains(r.Header.Get("Content-Type"), "text/html") && !strings.HasSuffix(strings.ToLower(q.Dest), ".html") {
			return errors.New("檔案回應大小或格式異常")
		}
		buf := make([]byte, 128<<10)
		for begin <= end {
			if work.Err() != nil {
				return work.Err()
			}
			size, er := r.Body.Read(buf[:min(int64(len(buf)), end-begin+1, block-begin%block)])
			if size > 0 {
				now := time.Now().UnixNano()
				t.first.CompareAndSwap(0, now)
				t.last.Store(now)
				if err := lim.wait(work, size); err != nil {
					return err
				}
				if k, er := f.WriteAt(buf[:size], begin); er != nil || k != size {
					return errors.New("硬碟寫入失敗")
				}
				mu.Lock()
				m.Off[begin/block] += int64(size)
				mu.Unlock()
				total.Add(int64(size))
				t.n.Add(int64(size))
				begin += int64(size)
			}
			if er != nil && begin <= end {
				return errors.New("伺服器提前中斷下載")
			}
		}
		return nil
	}
	retries, swaps, retuned := 0, 0, 0
	start := time.Now()
	last := start
	previous := total.Load()
	compareAt := start
	compared := previous
	var prevRate float64
	hadError := false
	var speed int64
	report := func() {
		send(M{"kind": "progress", "bytes": total.Load(), "speed": speed, "active": len(active), "target": cur, "ceiling": opts.Threads, "nodes": len(pool), "retries": retries, "swaps": swaps, "span": opts.Span, "limit": opts.Limit, "tuned": retuned})
	}
	tick := time.NewTicker(500 * time.Millisecond)
	defer tick.Stop()
	lastSave := start
	var issue error
	stop := ctx.Done()
	for {
		for ctx.Err() == nil && len(queue) > 0 && len(active) < cur {
			task := queue[0]
			queue = queue[1:]
			for task.tries == 0 && task.b-task.a+1 < opts.Span && len(queue) > cur-len(active)-1 && queue[0].a == queue[0].b && queue[0].a == task.b+1 && queue[0].tries == 0 && m.Off[queue[0].a] == 0 {
				task.b++
				queue = queue[1:]
			}
			idx := chooseNode(pool)
			pool[idx].active++
			pool[idx].tries++
			work, abort := context.WithCancel(ctx)
			t := &flight{chunk: task, idx: idx, start: time.Now(), cancel: abort}
			t.last.Store(t.start.UnixNano())
			active[t] = true
			go func(link string) { done <- finished{t, read(work, t, link)} }(pool[idx].url)
		}
		if last == start {
			report()
			last = start.Add(time.Nanosecond)
		}
		if len(active) == 0 {
			break
		}
		select {
		case <-stop:
			stop = nil
		case cmd := <-q.Settings:
			opts = cmd.norm()
			lim.set(opts.Limit)
			cur = opts.Threads
			if opts.Smart {
				cur = min(8, cur)
			}
			compareAt = time.Now()
			prevRate = 0
			compared = total.Load()
			retuned++
			excess := len(active) - cur
			for x := range active {
				if x.retired {
					excess--
				}
			}
			for x := range active {
				if excess <= 0 {
					break
				}
				if !x.retired {
					x.retired = true
					x.cancel()
					excess--
				}
			}
			report()
		case result := <-done:
			x := result.f
			x.cancel()
			delete(active, x)
			p := &pool[x.idx]
			p.active--
			if ctx.Err() != nil {
				continue
			}
			if result.err == nil {
				throughput := float64(x.n.Load()) / max(.001, time.Since(x.start).Seconds())
				if p.rate == 0 {
					p.rate = throughput
				} else {
					p.rate = .65*p.rate + .35*throughput
				}
				continue
			}
			task := x.chunk
			if !x.retired {
				msg := result.err.Error()
				if x.slow {
					result.err = errors.New("連線逾時，已保留進度")
					msg = result.err.Error()
					swaps++
				}
				if task.tries >= 2 || strings.Contains(msg, "硬碟") || strings.Contains(msg, "區段不符") || strings.Contains(msg, "HTTP 429") || strings.Contains(msg, "HTTP 403") && len(pool) == 1 || strings.Contains(msg, "HTTP 200") {
					issue = result.err
					cancel()
					continue
				}
				p.cool = time.Now().Add(7 * time.Second)
				p.rate *= .25
				task.tries++
				retries++
				hadError = true
			}
			queue = append(queue, chunk{})
			copy(queue[1:], queue)
			queue[0] = task
		case now := <-tick.C:
			count := total.Load()
			speed = int64(float64(count-previous) / max(.001, now.Sub(last).Seconds()))
			previous = count
			last = now
			if opts.Smart && now.Sub(compareAt) >= 4*time.Second && opts.Limit == 0 {
				rate := float64(count-compared) / now.Sub(compareAt).Seconds()
				cur = min(opts.Threads, target(opts, cur, rate, prevRate, hadError))
				prevRate = rate
				compareAt = now
				compared = count
				hadError = false
			}
			if opts.Limit == 0 {
				best := 0.0
				for _, p := range pool {
					best = max(best, p.rate)
				}
				for x := range active {
					if x.retired || x.slow {
						continue
					}
					age := now.Sub(x.start).Seconds()
					if now.UnixNano()-x.last.Load() > int64(12*time.Second) || age > 6 && len(pool) > 1 && x.tries == 0 && float64(x.n.Load())/age < best*.12 {
						x.slow = true
						x.cancel()
					}
				}
			}
			report()
			if now.Sub(lastSave) > 5*time.Second {
				lastSave = now
				if e := save(); e != nil {
					issue = e
					cancel()
				}
			}
		}
	}
	if e := save(); e != nil {
		return e
	}
	speed = 0
	report()
	if parent.Err() != nil {
		return errors.New("已暫停")
	}
	if issue != nil {
		return issue
	}
	if total.Load() != q.Size {
		return errors.New("下載不完整")
	}
	return nil
}
