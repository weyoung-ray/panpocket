// PanPocket 1.3.0. Browse one folder at a time. Only expand explicitly selected folders.
package main

import (
	"context"
	"fmt"
	b "github.com/qjfoidnh/BaiduPCS-Go/baidupcs"
	"github.com/tidwall/gjson"
	"io"
	"net/http"
	"path"
	"strconv"
	"strings"
	"time"
)

type Node struct {
	Rel, Remote, Fid, Digest string
	Size, Stamp              int64
	Folder                   bool
}

func validDir(s string) bool {
	if s == "/" {
		return true
	}
	if !strings.HasPrefix(s, "/") || path.Clean(s) != s || len(s) > 4096 {
		return false
	}
	for _, v := range strings.Split(s[1:], "/") {
		if !segment(v) {
			return false
		}
	}
	return true
}
func child(d, s string) bool {
	return validDir(d) && validDir(s) && s != "/" && strings.HasPrefix(s, strings.TrimSuffix(d, "/")+"/")
}
func entries(p *b.BaiduPCS, d string) []Node {
	if !validDir(d) {
		fail("網盤位置不正確")
	}
	fs, e := p.FilesDirectoriesList(d, b.DefaultOrderOptions)
	check(e)
	rows := make([]Node, 0, len(fs))
	for _, f := range fs {
		if f == nil || !segment(f.Filename) || f.Path != path.Join(d, f.Filename) || f.FsID == 0 || f.Size < 0 {
			fail("網盤檔案資訊異常")
		}
		rows = append(rows, Node{f.Filename, f.Path, fmt.Sprint(f.FsID), f.MD5, f.Size, f.Mtime, f.Isdir})
	}
	return rows
}
func expand(ctx context.Context, p *b.BaiduPCS, q req) []Node {
	if !validDir(q.Dir) || len(q.IDs) == 0 {
		fail("請先選取檔案")
	}
	want := map[string]bool{}
	for _, v := range q.IDs {
		want[v] = true
	}
	result := []Node{}
	var walkFolder func(string, string, int)
	walkFolder = func(dir, base string, level int) {
		if ctx.Err() != nil {
			fail("已取消")
		}
		if level > 80 {
			fail("目錄層數過多")
		}
		if level > 0 {
			send(M{"kind": "count", "bytes": len(result)})
		}
		for _, n := range entries(p, dir) {
			if level == 0 {
				if !want[n.Fid] {
					continue
				}
				delete(want, n.Fid)
			}
			n.Rel = path.Join(base, n.Rel)
			if n.Folder {
				walkFolder(n.Remote, n.Rel, level+1)
			} else {
				result = append(result, n)
			}
			if len(result) > 50000 {
				fail("選取項目超過五萬個檔案，請分批下載")
			}
		}
	}
	walkFolder(q.Dir, "", 0)
	if len(want) != 0 {
		fail("部分檔案已移動或變更，請重新整理")
	}
	if len(result) == 0 {
		fail("所選資料夾沒有可下載的檔案")
	}
	return result
}

// A root listing must be complete before issuing a transfer. Do not flatten folders.
func roots(ctx context.Context, p *b.BaiduPCS, q req, t map[string]string) ([]string, []string) {
	var ids, names []string
	seen := map[string]bool{}
	for pg := 1; pg <= 1000; pg++ {
		u := p.GenerateShareQueryURL("list", query(q, t, "", pg))
		r, e := http.NewRequestWithContext(ctx, "GET", u.String(), nil)
		check(e)
		r.Header.Set("Referer", "https://pan.baidu.com/s/"+q.Id)
		r.Header.Set("User-Agent", b.NetdiskUA)
		res, e := p.GetClient().Client.Do(r)
		check(e)
		raw, e := io.ReadAll(io.LimitReader(res.Body, 32<<20))
		res.Body.Close()
		check(e)
		j := gjson.ParseBytes(raw)
		a := j.Get("list")
		if res.StatusCode != 200 || !gjson.ValidBytes(raw) || !a.IsArray() || j.Get("errno").Int() != 0 {
			fail(fmt.Sprintf("無法列出分享內容 (%d)", j.Get("errno").Int()))
		}
		items := a.Array()
		for _, f := range items {
			id := f.Get("fs_id").String()
			name := f.Get("server_filename").String()
			if !numeric.MatchString(id) || !segment(name) || seen[id] {
				fail("分享清單不完整，請分批轉存")
			}
			seen[id] = true
			ids = append(ids, id)
			names = append(names, name)
		}
		if len(items) == 0 || !j.Get("has_more").Bool() && len(items) < 100 {
			if len(ids) == 0 || int64(len(ids)) < j.Get("total").Int() || len(items) == 0 && j.Get("has_more").Bool() {
				fail("無法確認分享是否完整")
			}
			return ids, names
		}
	}
	fail("項目過多，請分批轉存")
	return nil, nil
}
func saveAll(ctx context.Context, p *b.BaiduPCS, q req) {
	if !validDir(q.Dir) {
		fail("請選擇轉存位置")
	}
	t := verify(p, q)
	ids, names := roots(ctx, p, q, t)
	params := query(q, t, "", 1)
	for _, k := range []string{"num", "order", "desc", "clienttype", "page"} {
		delete(params, k)
	}
	m := p.ExtractShareInfo(p.GenerateShareQueryURL("list", params).String(), t["shareid"], t["share_uk"], t["bdstoken"])
	if m["ErrMsg"] != "success" {
		fail("取得轉存資訊失敗")
	}
	if count, err := strconv.Atoi(m["item_num"]); err != nil || count > len(ids) {
		fail("無法確認分享完整性，請分批轉存")
	}
	if ctx.Err() != nil {
		fail("已取消")
	}
	if q.Dir == "/PanPocket" {
		p.Mkdir(q.Dir)
	}
	existing := map[string]bool{}
	for _, n := range entries(p, q.Dir) {
		existing[strings.ToLower(n.Rel)] = true
	}
	for _, name := range names {
		if existing[strings.ToLower(name)] {
			base := []rune(names[0])
			if len(base) > 44 {
				base = base[:44]
			}
			for i := 2; ; i++ {
				leaf := fmt.Sprintf("%s (%d)", string(base), i)
				if !existing[strings.ToLower(leaf)] {
					q.Dir = path.Join(q.Dir, leaf)
					check(p.Mkdir(q.Dir))
					break
				}
			}
			break
		}
	}
	m["fs_id"] = "[" + strings.Join(ids, ",") + "]"
	m["path"] = q.Dir
	m["referer"] = "https://pan.baidu.com/s/" + q.Id
	p.UpdatePCSCookies(true)
	if ctx.Err() != nil {
		fail("已取消")
	}
	send(M{"kind": "saving", "remote": q.Dir})
	result := p.GenerateRequestQuery("POST", m)
	if result["ErrNo"] == "4" {
		fail("超過百度單次轉存上限，請將分享拆成較小批次")
	}
	if result["ErrNo"] != "0" {
		fail("百度未確認轉存，請先檢查目標資料夾與網盤空間")
	}
	// Never submit the same request twice on delayed visibility.
	send(M{"kind": "submitted", "remote": q.Dir, "names": names})
	for _, delay := range []time.Duration{350, 900, 1600, 2300} {
		select {
		case <-ctx.Done():
			return
		case <-time.After(time.Millisecond * delay):
		}
		got := map[string]bool{}
		for _, n := range entries(p, q.Dir) {
			got[n.Rel] = true
		}
		complete := true
		for _, name := range names {
			if !got[name] {
				complete = false
				break
			}
		}
		if complete {
			send(M{"kind": "confirmed", "remote": q.Dir})
			return
		}
	}
}
func cloudOp(ctx context.Context, p *b.BaiduPCS, q req) {
	switch q.Op {
	case "browse":
		nodes := entries(p, q.Dir)
		send(M{"kind": "files", "files": nodes})
		if q.Quota {
			if total, used, e := p.QuotaInfo(); e == nil {
				send(M{"kind": "quota", "total": total, "used": used})
			}
		}
	case "expand":
		send(M{"kind": "files", "files": expand(ctx, p, q)})
	case "mkdir":
		if !validDir(q.Dir) || !segment(q.Name) || strings.TrimSpace(q.Name) != q.Name || strings.ContainsAny(q.Name, "<>:*?|\"\r\n\t") {
			fail("資料夾名稱無效")
		}
		check(p.Mkdir(path.Join(q.Dir, q.Name)))
	case "saveall":
		saveAll(ctx, p, q)
	}
}
