package main

import (
	"bytes"
	"context"
	"fmt"
	"io"
	"net/http"
	"os"
	"strings"
	"sync"
	"sync/atomic"
	"testing"
	"time"
)

type ftransport func(*http.Request) (*http.Response, error)

func (f ftransport) RoundTrip(r *http.Request) (*http.Response, error) { return f(r) }

type slow struct{ io.Reader }

func (r slow) Read(p []byte) (int, error) { time.Sleep(3 * time.Millisecond); return r.Reader.Read(p) }
func TestResume(t *testing.T) {
	data := bytes.Repeat([]byte("0123456789abcde中文"), 580000)
	var received atomic.Int64
	c := &http.Client{Transport: ftransport(func(r *http.Request) (*http.Response, error) {
		var a, b int
		fmt.Sscanf(r.Header.Get("Range"), "bytes=%d-%d", &a, &b)
		received.Add(int64(b - a + 1))
		return &http.Response{StatusCode: 206, ContentLength: int64(b - a + 1), Header: http.Header{"Content-Range": []string{fmt.Sprintf("bytes %d-%d/%d", a, b, len(data))}}, Body: io.NopCloser(slow{bytes.NewReader(data[a : b+1])})}, nil
	})}
	q := req{Key: "A", Threads: 3, Dest: t.TempDir() + "/測試 影片.mp4", Size: int64(len(data))}
	ctx, stop := context.WithTimeout(context.Background(), 72*time.Millisecond)
	defer stop()
	if e := download(ctx, q, c, "https://test.invalid"); e == nil {
		t.Fatal("expected pause")
	}
	received.Store(0)
	if e := download(context.Background(), q, c, "https://test.invalid"); e != nil {
		t.Fatal(e)
	}
	if received.Load() <= 0 || received.Load() >= q.Size {
		t.Fatal("did not resume")
	}
	result, _ := os.ReadFile(q.Dest + ".partial")
	if !bytes.Equal(data, result) {
		t.Fatal("corrupt")
	}
	t.Log(q.Size, "bytes, resumed remaining", received.Load())
	received.Store(0)
	q.Key = "B"
	if e := download(context.Background(), q, c, "https://test.invalid"); e != nil || received.Load() != q.Size {
		t.Fatal("source mutation")
	}
}
func TestBadRange(t *testing.T) {
	for _, status := range []int{403, 200, 206} {
		q := req{Key: "x", Threads: 2, Size: block + 47, Dest: t.TempDir() + "/x"}
		c := &http.Client{Transport: ftransport(func(*http.Request) (*http.Response, error) {
			return &http.Response{StatusCode: status, ContentLength: 3, Body: io.NopCloser(strings.NewReader("bad"))}, nil
		})}
		if download(context.Background(), q, c, "https://test.invalid") == nil {
			t.Fatal("accepted bad range")
		}
		if _, e := os.Stat(q.Dest); e == nil {
			t.Fatal("published broken file")
		}
	}
}
func TestNestedShare(t *testing.T) {
	p := connect("BDUSS=example; STOKEN=example")
	var calls int
	var mu sync.Mutex
	p.GetClient().Client.Transport = ftransport(func(r *http.Request) (*http.Response, error) {
		mu.Lock()
		calls++
		mu.Unlock()
		s := "{\"errno\":0,\"list\":[{\"server_filename\":\"課程\",\"isdir\":1,\"path\":\"/課程\",\"fs_id\":1234567890123456789}]}"
		if r.URL.Query().Get("dir") == "/課程" {
			s = "{\"errno\":0,\"list\":[{\"server_filename\":\"01.mp4\",\"size\":123,\"fs_id\":1234567890123456788}]}"
		}
		return &http.Response{StatusCode: 200, Body: io.NopCloser(strings.NewReader(s))}, nil
	})
	a := shareFiles(context.Background(), p, req{Id: "1abcde"}, map[string]string{})
	if len(a) != 1 || a[0].Rel != "課程/01.mp4" || a[0].Fid != "1234567890123456788" || calls != 2 {
		t.Fatal(a)
	}
}

func TestChosenTransferThroughClient(t *testing.T) {
	p := connect("BDUSS=demo; STOKEN=demo")
	dir := "/PanPocket/0123456789abcdef0123456789abcdef"
	q := req{Op: "fetch", Id: "1abcde", Code: "4567", Name: "目錄/課程.txt", Fid: "182233445566778899", Dir: dir, Dest: t.TempDir() + "/課程.txt", Size: 5, Threads: 2}
	transfers := 0
	runtimeTransport := http.DefaultTransport
	defer func() { http.DefaultTransport = runtimeTransport }()
	tr := ftransport(func(r *http.Request) (*http.Response, error) {
		payload := "{}"
		h := http.Header{}
		status := 200
		if r.Body != nil {
			defer r.Body.Close()
		}
		switch r.URL.Path {
		case "/s/1abcde":
			payload = `{"loginstate":1,"shareid":123,"share_uk":456,"bdstoken":"example"}`
		case "/share/verify":
			payload = `{"errno":0,"randsk":"example"}`
		case "/share/list":
			payload = `{"errno":0,"list":[{"fs_id":11222,"isdir":1,"server_filename":"目錄"},{"fs_id":77777,"server_filename":"其他.txt"}]}`
		case "/share/transfer":
			transfers++
			r.ParseForm()
			if r.Form.Get("fsidlist") != "["+q.Fid+"]" || r.Form.Get("path") != dir {
				t.Fatalf("transfer mismatch %v", r.Form)
			}
			payload = `{"errno":0,"info":[{"path":"課程.txt"}]}`
		case "/api/list", "/rest/2.0/pcs/file":
			switch r.URL.Query().Get("method") {
			case "mkdir":
				payload = `{"fs_id":33,"isdir":1}`
			case "locatedownload":
				payload = `{"urls":[{"url":"https://example.baidupcs.com/data","encrypt":0}]}`
			default:
				payload = `{"errno":0,"list":[{"fs_id":229923,"size":5,"server_filename":"課程.txt","path":"` + dir + `/課程.txt","isdir":0,"md5":"5d41402abc4b2a76b9719d911017c592"}]}`
			}
		case "/data":
			status = 206
			h.Set("Content-Range", "bytes 0-4/5")
			payload = "hello"
		default:
			t.Fatalf("unexpected endpoint %s", r.URL.Path)
		}
		return &http.Response{Request: r, StatusCode: status, Header: h, ContentLength: int64(len(payload)), Body: io.NopCloser(strings.NewReader(payload))}, nil
	})
	p.GetClient().Client.Transport = tr
	http.DefaultTransport = tr
	startWith(context.Background(), q, p)
	data, e := os.ReadFile(q.Dest)
	if e != nil || string(data) != "hello" || transfers != 1 {
		t.Fatal("selected file failed", e)
	}
	if _, err := os.Stat(q.Dest + ".ppstate"); !os.IsNotExist(err) {
		t.Fatal("unexpected sidecar")
	}
}
