package main

import (
	"bytes"
	"context"
	"encoding/json"
	"io"
	"net/http"
	"os"
	"strings"
	"testing"
)

func TestDirectShare(t *testing.T) {
	old := encoder
	var output bytes.Buffer
	encoder = json.NewEncoder(&output)
	defer func() { encoder = old }()
	p := connect("BDUSS=demo; STOKEN=demo")
	oldTransport := http.DefaultTransport
	defer func() { http.DefaultTransport = oldTransport }()
	mode := "ok"
	requests := 0
	tr := ftransport(func(r *http.Request) (*http.Response, error) {
		if r.Body != nil {
			defer r.Body.Close()
		}
		var payload string
		status, header := 200, http.Header{}
		switch r.URL.Path {
		case "/s/1abcde":
			payload = `{"loginstate":1,"shareid":123,"share_uk":456,"bdstoken":"example"}`
		case "/share/verify":
			payload = `{"errno":0,"randsk":"test%2Bkey"}`
		case "/share/list":
			switch r.URL.Query().Get("dir") {
			case "":
				payload = `{"errno":0,"list":[{"fs_id":77,"server_filename":"folder","path":"/folder","isdir":1}]}`
			case "/folder":
				payload = `{"errno":0,"list":[{"fs_id":777,"server_filename":"skip.txt","size":9},{"fs_id":1234567890123456789,"server_filename":"a.txt","size":5,"server_mtime":123,"md5":"5d41402abc4b2a76b9719d911017c592"}]}`
			}
		case "/share/tplconfig":
			if r.URL.Query().Get("surl") != "abcde" {
				t.Fatal("wrong share")
			}
			payload = `{"errno":0,"data":{"sign":"testsign","timestamp":1234}}`
		case "/api/sharedownload":
			r.ParseForm()
			if r.PostForm.Get("fid_list") != "[1234567890123456789]" || r.PostForm.Get("extra") != `{"sekey":"test+key"}` || r.URL.Query().Get("sign") != "testsign" {
				t.Fatal("unexpected file request")
			}
			payload = `{"errno":0,"list":[{"dlink":"https://example.baidupcs.com/data"}]}`
			if mode == "denied" {
				payload = `{"errno":-20}`
			}
			if mode == "invalid" {
				payload = `{"errno":0,"list":[{"dlink":"https://example.invalid/data"}]}`
			}
		case "/data":
			requests++
			status = 206
			header.Set("Content-Range", "bytes 0-4/5")
			payload = "hello"
		default:
			t.Fatalf("unexpected endpoint or drive mutation %s", r.URL.Path)
		}
		return &http.Response{StatusCode: status, Request: r, Header: header, Body: io.NopCloser(strings.NewReader(payload)), ContentLength: int64(len(payload))}, nil
	})
	p.GetClient().Client.Transport = tr
	http.DefaultTransport = tr
	ctx := context.Background()
	q := req{Op: "list", Id: "1abcde", Code: "1234"}
	startWith(ctx, q, p)
	if !strings.Contains(output.String(), "folder/a.txt") || !strings.Contains(output.String(), "folder/skip.txt") || requests != 0 {
		t.Fatal("incomplete preview or premature download")
	}
	q.Op, q.Name, q.Remote, q.Fid = "direct", "folder/a.txt", "/folder", "1234567890123456789"
	q.Stamp, q.Size, q.Digest = 123, 5, "5d41402abc4b2a76b9719d911017c592"
	q.Dest = t.TempDir() + "/a.txt"
	for _, mode = range []string{"changed", "denied", "invalid"} {
		bad := q
		if mode == "changed" {
			bad.Stamp++
		}
		func() {
			defer func() {
				if recover() == nil || requests != 0 {
					t.Fatal("unexpected download", mode)
				}
			}()
			startWith(ctx, bad, p)
		}()
	}
	mode = "ok"
	startWith(ctx, q, p)
	data, err := os.ReadFile(q.Dest)
	if err != nil || string(data) != "hello" || requests != 1 || strings.Contains(output.String(), "testsign") || strings.Contains(output.String(), "stored") {
		t.Fatal("direct download or output mismatch")
	}
}
