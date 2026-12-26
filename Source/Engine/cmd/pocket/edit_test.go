package main

import (
	"context"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"strings"
	"testing"
)

func TestCloudEdits(t *testing.T) {
	for _, op := range []string{"caseOnly", "rename", "relocate", "duplicate", "trash", "stale", "collision", "missingConsent", "inside", "invalid", "denied", "ambiguous"} {
		t.Run(op, func(t *testing.T) {
			p := connect("BDUSS=demo; STOKEN=demo")
			sent := 0
			done := false
			var params struct {
				List []struct{ Path, From, To string }
			}
			tr := ftransport(func(r *http.Request) (*http.Response, error) {
				data := "{}"
				defer func() {
					if r.Body != nil {
						r.Body.Close()
					}
				}()
				if r.URL.Path == "/api/list" {
					var list []map[string]any
					d := r.URL.Query().Get("dir")
					add := func(id int, name string, folder int) {
						list = append(list, map[string]any{"fs_id": id, "isdir": folder, "path": d + "/" + name, "server_filename": name})
					}
					if d == "/src" {
						if !done || op == "duplicate" {
							add(444, "分類", 1)
							add(555, "file.txt", 0)
						} else if op == "caseOnly" {
							add(444, "分類", 1)
							add(555, "FILE.txt", 0)
						} else if op == "rename" {
							add(444, "整理", 1)
							add(555, "file.txt", 0)
						}
						if op == "collision" {
							add(111, "整理", 0)
						}
					} else if d == "/to" && done {
						add(444, "分類", 1)
						add(555, "file.txt", 0)
					}
					raw, _ := json.Marshal(list)
					data = fmt.Sprintf(`{"errno":0,"list":%s}`, raw)
				} else {
					sent++
					if sent > 1 {
						t.Fatal("mutation repeated")
					}
					if r.Method != "POST" || r.URL.Path != "/rest/2.0/pcs/file" {
						t.Fatal(r.URL.Path)
					}
					if op == "ambiguous" {
						return nil, io.ErrUnexpectedEOF
					}
					if op == "denied" {
						data = `{"error_code":31061,"error_msg":"conflict"}`
					} else {
						expected := map[string]string{"caseOnly": "move", "rename": "move", "relocate": "move", "duplicate": "copy", "trash": "delete"}[op]
						if r.URL.Query().Get("method") != expected {
							t.Fatal("wrong API", op)
						}
						if e := r.ParseMultipartForm(1 << 20); e != nil {
							t.Fatal(e)
						}
						if e := json.Unmarshal([]byte(r.FormValue("param")), &params); e != nil {
							t.Fatal(e)
						}
						done = true
					}
				}
				return &http.Response{Request: r, StatusCode: 200, Header: http.Header{}, ContentLength: int64(len(data)), Body: io.NopCloser(strings.NewReader(data))}, nil
			})
			p.GetClient().Client.Transport = tr
			q := req{Dir: "/src", Name: "整理", Target: "/to", Items: entries(p, "/src")[:2], Confirm: true, Op: op}
			switch op {
			case "caseOnly":
				q.Op = "rename"
				q.Items = q.Items[1:]
				q.Name = "FILE.txt"
			case "rename", "collision":
				q.Op = "rename"
				q.Items = q.Items[:1]
			case "inside":
				q.Op = "relocate"
				q.Target = "/src/分類/sub"
			case "stale":
				q.Op = "trash"
				q.Items[0].Fid = "1234"
			case "missingConsent":
				q.Op = "trash"
				q.Confirm = false
			case "invalid":
				q.Op = "rename"
				q.Items = q.Items[:1]
				q.Name = "../old"
			case "denied", "ambiguous":
				q.Op = "trash"
			}
			var failure any
			func() { defer func() { failure = recover() }(); startWith(context.Background(), q, p) }()
			if op == "denied" || op == "ambiguous" {
				if failure == nil || sent != 1 {
					t.Fatal(failure, sent)
				}
				return
			}
			if op != q.Op && op != "caseOnly" {
				if failure == nil || sent != 0 {
					t.Fatal(op, failure, sent)
				}
				return
			}
			if failure != nil || len(params.List) != len(q.Items) || sent != 1 {
				t.Fatal(failure, sent, params)
			}
			for i, x := range params.List {
				n := q.Items[i]
				if op == "trash" {
					if x.Path != n.Remote {
						t.Fatal(x)
					}
				} else {
					want := "/to/" + n.Rel
					if op == "rename" {
						want = "/src/整理"
					}
					if op == "caseOnly" {
						want = "/src/FILE.txt"
					}
					if x.From != n.Remote || x.To != want {
						t.Fatal(x)
					}
				}
			}
		})
	}
}
