package main

import (
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"os"
	"strings"
	"testing"
)

// Pipe through the same upstream client as the shipped engine with a local fixture.
func TestDriveLifecycle(t *testing.T) {
	for _, collision := range []bool{false, true} {
		t.Run(fmt.Sprint(collision), func(t *testing.T) {
			ctx := context.Background()
			p := connect("BDUSS=demo; STOKEN=demo")
			const root = "/軟體收藏"
			target := root
			if collision {
				target += "/旅行 (2)"
			}
			ntransfer, nmkdir := 0, 0
			old := http.DefaultTransport
			defer func() { http.DefaultTransport = old }()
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
					payload = `{"errno":0,"list":[{"fs_id":1122222222222222222,"isdir":1,"server_filename":"旅行"},{"fs_id":77777,"server_filename":"其他.txt"}]}`
				case "/share/transfer":
					ntransfer++
					r.ParseForm()
					if r.Form.Get("fsidlist") != "[1122222222222222222,77777]" || r.Form.Get("path") != target {
						t.Fatalf("wrong ids or target %v", r.Form)
					}
					payload = `{"errno":0,"info":[{"path":"旅行"},{"path":"其他.txt"}]}`
				case "/api/list":
					d := r.URL.Query().Get("dir")
					switch {
					case d == root && ntransfer == 0:
						payload = `{"errno":0,"list":[]}`
						if collision {
							payload = `{"errno":0,"list":[{"fs_id":12,"isdir":1,"path":"/軟體收藏/旅行","server_filename":"旅行"}]}`
						}
					case d == target:
						payload = fmt.Sprintf(`{"errno":0,"list":[{"fs_id":999,"path":"%s/旅行","isdir":1,"server_filename":"旅行"},{"fs_id":888,"path":"%s/其他.txt","server_filename":"其他.txt","size":6}]}`, target, target)
					case d == target+"/旅行":
						payload = fmt.Sprintf(`{"errno":0,"list":[{"fs_id":444000000000001111,"path":"%s/旅行/檔案.txt","size":5,"server_filename":"檔案.txt","server_mtime":1700001}]}`, target)
					default:
						t.Fatalf("unselected folder requested %v", d)
					}
				case "/rest/2.0/pcs/file":
					switch r.URL.Query().Get("method") {
					case "mkdir":
						nmkdir++
						payload = `{"fs_id":33,"isdir":1}`
					case "locatedownload":
						payload = `{"urls":[{"url":"https://example.baidupcs.com/data","encrypt":0}]}`
					case "meta":
						payload = fmt.Sprintf(`{"list":[{"fs_id":444000000000001111,"server_filename":"檔案.txt","path":"%s/旅行/檔案.txt","size":5,"mtime":1700001,"md5":"5d41402abc4b2a76b9719d911017c592"}]}`, target)
					default:
						t.Fatal("unexpected operation", r.URL)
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
			saveAll(ctx, p, req{Dir: root, Id: "1abcde", Code: "1234"})
			if collision != (nmkdir == 1) {
				t.Fatal("collision handling")
			}
			rows := entries(p, target)
			if len(rows) != 2 || !rows[0].Folder || rows[1].Size != 6 {
				t.Fatal(rows)
			}
			chosen := expand(ctx, p, req{Dir: target, IDs: []string{"999"}})
			if len(chosen) != 1 || chosen[0].Rel != "旅行/檔案.txt" || chosen[0].Fid != "444000000000001111" || chosen[0].Stamp != 1700001 {
				t.Fatal(chosen)
			}
			x := chosen[0]
			file := t.TempDir() + "/" + x.Rel
			q := req{Op: "fetch", Size: x.Size, Remote: x.Remote, CloudID: x.Fid, Dir: target, Dest: file, Stamp: x.Stamp, Clean: true}
			startWith(ctx, q, p)
			data, e := os.ReadFile(file)
			if ntransfer != 1 || e != nil || string(data) != "hello" {
				t.Fatalf("failed %d %s %v", ntransfer, data, e)
			}
			q.Stamp++
			q.Dest = file + ".new"
			defer func() {
				if recover() == nil {
					t.Fatal("changed cloud not detected")
				}
			}()
			startWith(ctx, q, p)
		})
	}
}
func TestCloudPaths(t *testing.T) {
	for _, d := range []string{"", "/x/../private", "no", "/x//test", "/dir/", "//", "/a\\file"} {
		if validDir(d) {
			t.Fatal(d)
		}
	}
	if !child("/", "/root.txt") || !child("/x", "/x/x") || child("/x", "/xyz/t") || child("/x", "/x/../e") {
		t.Fatal("scope")
	}
}
func TestOldStateProtected(t *testing.T) {
	file := t.TempDir() + "/part"
	state, _ := json.Marshal(mark{"old", []int64{2}})
	os.WriteFile(file+".partial", []byte("abcde"), 0600)
	os.WriteFile(file+".ppstate", state, 0600)
	e := download(context.Background(), req{Size: 5, Key: "new", CloudID: "1", Dest: file}, http.DefaultClient, "")
	got, _ := os.ReadFile(file + ".ppstate")
	if e == nil || !bytes.Equal(got, state) {
		t.Fatal("overwrote mismatched state")
	}
}
