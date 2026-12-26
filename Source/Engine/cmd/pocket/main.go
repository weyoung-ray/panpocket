// PanPocket 1.6.0 RC1. JSON lines on inherited pipes. No credential files or listeners.
package main

import (
	"bufio"
	"context"
	"crypto/md5"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	b "github.com/qjfoidnh/BaiduPCS-Go/baidupcs"
	"github.com/tidwall/gjson"
	"io"
	"net/http"
	"net/url"
	"os"
	"path"
	"regexp"
	"strconv"
	"strings"
	"sync"
	"time"
)

type req struct {
	Items    []Node
	Target   string
	Confirm  bool
	Adopt    bool
	Smart    bool
	Span     int
	Feeds    []string
	Settings chan tune

	Digest                                                            string
	IDs                                                               []string
	Quota                                                             bool
	Stamp                                                             int64
	Op, Session, Id, Code, Name, CloudID, Fid, Dir, Remote, Dest, Key string
	Size, Limit                                                       int64
	Threads                                                           int
	Clean                                                             bool
}
type File struct {
	Rel, Fid, Remote string
	Size             int64
}
type M = map[string]any

var encoder = json.NewEncoder(os.Stdout)
var output sync.Mutex

func send(m M)      { output.Lock(); defer output.Unlock(); encoder.Encode(m) }
func fail(s string) { panic(s) }
func check(e error) {
	if e != nil {
		if c, ok := e.(interface{ GetRemoteErrCode() int }); ok && c.GetRemoteErrCode() != 0 {
			fail("百度錯誤 " + strconv.Itoa(c.GetRemoteErrCode()))
		}
		fail("連線或網盤操作失敗")
	}
}
func allowed(s string) bool {
	h := strings.ToLower(s)
	for _, t := range []string{"baidu.com", "baidupcs.com", "baidubce.com", "bcebos.com", "baiducontent.com"} {
		if h == t || strings.HasSuffix(h, "."+t) {
			return true
		}
	}
	return false
}
func redirect(r *http.Request, via []*http.Request) error {
	if len(via) > 8 || r.URL.Scheme != "https" || !allowed(r.URL.Hostname()) {
		return errors.New("redirect")
	}
	return nil
}
func connect(s string) *b.BaiduPCS {
	if !strings.Contains(s, "BDUSS=") || !strings.Contains(s, "STOKEN=") {
		fail("請重新登入百度")
	}
	p := b.NewPCSWithCookieStr(266719, s)
	p.SetHTTPS(true)
	p.SetPanUserAgent(b.NetdiskUA)
	p.SetPCSAddr("pcs.baidu.com")
	p.SetUID(24)
	c := p.GetClient()
	c.CheckRedirect = redirect
	c.SetKeepAlive(true)
	c.SetTimeout(40 * time.Second)
	return p
}

var numeric = regexp.MustCompile("^[0-9]{1,23}$")
var folder = regexp.MustCompile("^/PanPocket/[a-f0-9]{32}$")

func verify(p *b.BaiduPCS, q req) map[string]string {
	if !regexp.MustCompile("^1[0-9a-zA-Z_-]{4,22}$").MatchString(q.Id) || !regexp.MustCompile("^[a-zA-Z0-9]{4}$").MatchString(q.Code) {
		fail("請檢查網址與提取碼")
	}
	t := p.AccessSharePage(q.Id, true)
	if t["ErrMsg"] != "0" {
		fail("無法讀取分享，請確認登入及連結效期")
	}
	link := p.GenerateShareQueryURL("verify", map[string]string{"shareid": t["shareid"], "time": fmt.Sprint(time.Now().UnixMilli()), "clienttype": "1", "uk": t["share_uk"]})
	v := p.PostShareQuery(link.String(), "https://pan.baidu.com/s/"+q.Id, map[string]string{"pwd": q.Code, "vcode": "null", "vcode_str": "null", "bdstoken": t["bdstoken"]})
	if v["ErrMsg"] != "0" {
		if strings.Contains(v["ErrMsg"], "提取码") {
			fail("提取碼錯誤")
		}
		fail("分享驗證失敗，請確認提取碼或重新登入")
	}
	p.UpdatePCSCookies(true)
	t = p.AccessSharePage(q.Id, false)
	if t["ErrMsg"] != "0" || t["shareid"] == "" {
		fail("無法取得分享資訊")
	}
	return t
}
func query(q req, t map[string]string, dir string, n int) map[string]string {
	m := map[string]string{"bdstoken": t["bdstoken"], "web": "5", "app_id": b.PanAppID, "shorturl": q.Id[1:], "channel": "chunlei", "page": strconv.Itoa(n), "num": "100", "order": "name", "desc": "0", "clienttype": "0"}
	if dir == "" {
		m["root"] = "1"
	} else {
		m["dir"] = dir
		m["uk"] = t["share_uk"]
		m["shareid"] = t["shareid"]
	}
	return m
}
func segment(s string) bool {
	return s != "" && s != "." && s != ".." && !strings.ContainsAny(s, "/\x00\\")
}
func walk(p *b.BaiduPCS, q req, t map[string]string) []File {
	var all []File
	seen := map[string]bool{}
	var visit func(string, string, int)
	visit = func(dir, base string, depth int) {
		if depth > 60 || len(seen) > 50000 {
			fail("分享目錄過大，請拆分分享")
		}
		for pg := 1; pg <= 2000; pg++ {
			u := p.GenerateShareQueryURL("list", query(q, t, dir, pg))
			h, _ := http.NewRequest("GET", u.String(), nil)
			h.Header.Set("Referer", "https://pan.baidu.com/s/"+q.Id)
			h.Header.Set("User-Agent", b.NetdiskUA)
			res, e := p.GetClient().Client.Do(h)
			check(e)
			data, e := io.ReadAll(io.LimitReader(res.Body, 32<<20))
			res.Body.Close()
			check(e)
			j := gjson.ParseBytes(data)
			items := j.Get("list")
			if !items.IsArray() || j.Get("errno").Int() != 0 {
				fail(fmt.Sprintf("無法列出分享內容 (%d)", j.Get("errno").Int()))
			}
			arr := items.Array()
			before := len(seen)
			for _, a := range arr {
				id := a.Get("fs_id").String()
				name := a.Get("server_filename").String()
				if !numeric.MatchString(id) || !segment(name) {
					fail("無法辨識分享檔名或編號")
				}
				if seen[id] {
					continue
				}
				seen[id] = true
				rel := path.Join(base, name)
				if a.Get("isdir").Int() == 1 {
					d := a.Get("path").String()
					if d == "" {
						fail("無法取得子資料夾")
					}
					visit(d, rel, depth+1)
				} else {
					all = append(all, File{rel, id, "", a.Get("size").Int()})
				}
			}
			if len(arr) == 0 || len(seen) == before || len(arr) < 100 && !j.Get("has_more").Bool() {
				break
			}
		}
	}
	visit("", "", 0)
	return all
}
func transfer(p *b.BaiduPCS, q req, t map[string]string, only bool) {
	if !folder.MatchString(q.Dir) {
		fail("轉存資料夾無效")
	}
	params := query(q, t, "", 1)
	for _, k := range []string{"num", "order", "desc", "clienttype", "page"} {
		delete(params, k)
	}
	u := p.GenerateShareQueryURL("list", params).String()
	m := p.ExtractShareInfo(u, t["shareid"], t["share_uk"], t["bdstoken"])
	if m["ErrMsg"] != "success" || m["item_num"] == "0" {
		fail("無法讀取轉存項目")
	}
	if only {
		if !numeric.MatchString(q.Fid) {
			fail("缺少檔案編號")
		}
		m["fs_id"] = "[" + q.Fid + "]"
	} else if m["item_num"] == "100" {
		fail("相容模式無法保證完整清單，請分批分享")
	}
	m["path"] = q.Dir
	m["referer"] = "https://pan.baidu.com/s/" + q.Id
	p.UpdatePCSCookies(true)
	p.Mkdir("/PanPocket")
	if e := p.Mkdir(q.Dir); e != nil {
		fs, err := p.FilesDirectoriesList(q.Dir, b.DefaultOrderOptions)
		if err != nil {
			check(e)
		}
		if len(fs) > 0 {
			return
		}
	}
	r := p.GenerateRequestQuery("POST", m)
	if r["ErrNo"] != "0" {
		if r["ErrNo"] == "4" {
			fail("已達百度轉存上限")
		}
		fail("轉存失敗，請檢查帳號空間或使用相容模式")
	}
}
func cloud(p *b.BaiduPCS, q req) []File {
	if !folder.MatchString(q.Dir) {
		fail("資料夾無效")
	}
	var out []File
	var visit func(string, string, int)
	visit = func(dir, base string, level int) {
		if level > 60 || len(out) > 50000 {
			fail("資料夾過大")
		}
		a, e := p.FilesDirectoriesList(dir, b.DefaultOrderOptions)
		check(e)
		for _, f := range a {
			if !strings.HasPrefix(f.Path, q.Dir+"/") || !segment(f.Filename) {
				fail("無效的網盤路徑")
			}
			rel := path.Join(base, f.Filename)
			if f.Isdir {
				visit(f.Path, rel, level+1)
			} else {
				out = append(out, File{rel, fmt.Sprint(f.FsID), f.Path, f.Size})
			}
		}
	}
	visit(q.Dir, "", 0)
	return out
}
func locate(p *b.BaiduPCS, s string) ([]string, *http.Client) {
	d, e := p.LocateDownload(s)
	check(e)
	us := d.URLStrings(true)
	var feeds []string
	seen := map[string]bool{}
	jar := p.GetClient().Jar
	for _, u := range us {
		if !allowed(u.Hostname()) || strings.HasPrefix(u.Host, "nb.cache") {
			continue
		}
		if seen[u.String()] || u.User != nil || u.Scheme != "https" {
			continue
		}
		seen[u.String()] = true
		origin, _ := url.Parse("https://pcs.baidu.com/")
		if !strings.HasSuffix(u.Hostname(), ".baidu.com") {
			jar.SetCookies(u, jar.Cookies(origin))
		}
		feeds = append(feeds, u.String())
		if len(feeds) == 6 {
			break
		}
	}
	if len(feeds) == 0 {
		fail("沒有可用的下載位置")
	}
	var transport http.RoundTripper = http.DefaultTransport
	if t, ok := transport.(*http.Transport); ok {
		cp := t.Clone()
		cp.MaxIdleConnsPerHost = 24
		cp.MaxIdleConns = 64
		cp.ResponseHeaderTimeout = 18 * time.Second
		transport = cp
	}
	return feeds, &http.Client{Jar: jar, Transport: transport, CheckRedirect: redirect}
}
func start(ctx context.Context, q req) {
	startWith(ctx, q, connect(q.Session))
}
func startWith(ctx context.Context, q req, p *b.BaiduPCS) {
	switch q.Op {
	case "rename", "relocate", "duplicate", "trash":
		editCloud(ctx, p, q)
	case "browse", "expand", "mkdir", "saveall":
		cloudOp(ctx, p, q)
	case "check":
		total, used, err := p.QuotaInfo()
		check(err)
		if total <= 0 {
			fail("請重新登入百度")
		}
		uid, _ := p.UK()
		owner := ""
		if uid > 0 {
			owner = fmt.Sprint(uid)
		}
		send(M{"kind": "quota", "total": total, "used": used, "owner": owner})
	case "list", "compat":
		t := verify(p, q)
		var fs []File
		if q.Op == "list" {
			fs = walk(p, q, t)
		} else {
			transfer(p, q, t, false)
			send(M{"kind": "stored", "dir": q.Dir})
			time.Sleep(2 * time.Second)
			fs = cloud(p, q)
		}
		if len(fs) == 0 {
			fail("沒有取得檔案清單")
		}
		send(M{"kind": "files", "files": fs})
	case "fetch":
		if q.Size < 0 || q.Remote == "" && !folder.MatchString(q.Dir) || q.Remote != "" && (!validDir(q.Dir) || !folder.MatchString(q.Dir) && !numeric.MatchString(q.CloudID)) {
			fail("任務格式錯誤")
		}
		if q.Remote == "" {
			send(M{"kind": "phase", "text": "正在轉存"})
			transfer(p, q, verify(p, q), true)
			time.Sleep(1600 * time.Millisecond)
			fs := cloud(p, q)
			if len(fs) != 1 || fs[0].Size != q.Size || path.Base(fs[0].Rel) != path.Base(q.Name) {
				fail("轉存結果與選取檔案不符，請重新選檔")
			}
			q.Remote = fs[0].Remote
			q.CloudID = fs[0].Fid
			send(M{"kind": "stored", "remote": q.Remote, "cloudid": q.CloudID})
		}
		if ctx.Err() != nil {
			fail("已暫停")
		}
		if !child(q.Dir, q.Remote) {
			fail("不正確的檔案位置")
		}
		meta, err := p.FilesDirectoriesMeta(q.Remote)
		check(err)
		if meta.Isdir || meta.Path != "" && meta.Path != q.Remote || q.Stamp > 0 && meta.Mtime > 0 && q.Stamp != meta.Mtime && !(len(q.Digest) == 32 && strings.EqualFold(q.Digest, meta.MD5)) || meta.Size != q.Size || q.CloudID != "" && q.CloudID != fmt.Sprint(meta.FsID) {
			fail("雲端檔案已變動，請重新選取")
		}
		url := ""
		client := http.DefaultClient
		if q.Size != 0 {
			q.Feeds, client = locate(p, q.Remote)
			url = q.Feeds[0]
		}
		q.Key = fmt.Sprintf("%d:%d:%s", meta.FsID, q.Size, meta.MD5)
		e := download(ctx, q, client, url)
		if e != nil {
			fail(e.Error())
		}
		// Save a local content receipt even where the provider omits a full-file checksum.
		{
			compare := (len(meta.BlockList) == 1 || q.Adopt) && validHash(meta.MD5)
			send(M{"kind": "phase", "text": "驗證檔案"})
			f, e := os.Open(q.Dest + ".partial")
			check(e)
			h := md5.New()
			_, e = io.CopyBuffer(h, &verifyReader{ctx: ctx, r: f}, make([]byte, 1<<20))
			f.Close()
			check(e)
			local := hex.EncodeToString(h.Sum(nil))
			if compare && local != strings.ToLower(meta.MD5) {
				os.Rename(q.Dest+".ppstate", q.Dest+".ppstate.invalid")
				fail("檔案校驗失敗，請從網盤重新選取並另存")
			}
			send(M{"kind": "receipt", "receipt": local})
		}
		if ctx.Err() != nil {
			fail("已暫停")
		}
		if _, e = os.Stat(q.Dest); !os.IsNotExist(e) {
			fail("目標已存在，未覆蓋")
		}
		if e = os.Rename(q.Dest+".partial", q.Dest); e != nil {
			fail("無法完成檔案更名")
		}
		os.Remove(q.Dest + ".ppstate")

	default:
		fail("無效指令")
	}
	send(M{"kind": "done"})
}
func main() {
	defer func() {
		if v := recover(); v != nil {
			s, ok := v.(string)
			if !ok || len(s) > 132 || strings.ContainsAny(s, "\\/?=") {
				s = "下載引擎發生錯誤"
			}
			send(M{"kind": "error", "text": s})
		}
	}()
	in := bufio.NewReader(os.Stdin)
	line, e := in.ReadBytes('\n')
	check(e)
	var q req
	check(json.Unmarshal(line, &q))
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	q.Settings = make(chan tune, 1)
	go readControls(in, q.Settings, cancel)
	start(ctx, q)
}
func ua() string { return b.NetdiskUA }
