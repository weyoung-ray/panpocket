package main

import (
	"context"
	"encoding/json"
	"fmt"
	b "github.com/qjfoidnh/BaiduPCS-Go/baidupcs"
	"github.com/tidwall/gjson"
	"io"
	"net/http"
	"net/url"
	"path"
	"strings"
)

// Only request share metadata and provider-issued download URLs. Never call the
// save-to-drive path, even if the provider refuses or a signed URL expires.
func shareJSON(ctx context.Context, p *b.BaiduPCS, q req, endpoint string, form url.Values) gjson.Result {
	method := http.MethodGet
	if form != nil {
		method = http.MethodPost
	}
	r, err := http.NewRequestWithContext(ctx, method, endpoint, strings.NewReader(form.Encode()))
	check(err)
	r.Header.Set("User-Agent", b.NetdiskUA)
	r.Header.Set("Referer", "https://pan.baidu.com/s/"+q.Id)
	if form != nil {
		r.Header.Set("Content-Type", "application/x-www-form-urlencoded")
	}
	res, err := p.GetClient().Client.Do(r)
	check(err)
	defer res.Body.Close()
	body, err := io.ReadAll(io.LimitReader(res.Body, 32<<20))
	check(err)
	j := gjson.ParseBytes(body)
	if res.StatusCode != http.StatusOK || !gjson.ValidBytes(body) || !j.Get("errno").Exists() {
		fail("無法讀取百度分享回應，請確認登入與連結效期")
	}
	if code := j.Get("errno").Int(); code != 0 {
		fail(fmt.Sprintf("百度未允許直接下載（%d），未轉存。可改選「轉存後選檔」。", code))
	}
	return j
}

// Remote holds the parent within this share, never a personal drive location.
// On resume, recheck just that directory instead of walking the entire tree.
func shareFiles(ctx context.Context, p *b.BaiduPCS, q req, t map[string]string) []Node {
	var files []Node
	seen := map[string]bool{}
	var visit func(string, string, int)
	visit = func(dir, base string, depth int) {
		if depth > 60 {
			fail("分享目錄層數過多")
		}
		count := 0
		for pg := 1; pg <= 2000; pg++ {
			if ctx.Err() != nil {
				fail("已取消")
			}
			u := p.GenerateShareQueryURL("list", query(q, t, dir, pg))
			j := shareJSON(ctx, p, q, u.String(), nil)
			list := j.Get("list")
			if !list.IsArray() {
				fail("無法列出分享內容")
			}
			items := list.Array()
			for _, a := range items {
				id, name := a.Get("fs_id").String(), a.Get("server_filename").String()
				if !numeric.MatchString(id) || !segment(name) || seen[id] {
					fail("分享清單異常，請重新選取")
				}
				seen[id] = true
				count++
				if len(seen) > 50000 {
					fail("分享目錄過大，請拆分分享")
				}
				if q.Op == "direct" && id != q.Fid {
					continue
				}
				rel := path.Join(base, name)
				if a.Get("isdir").Int() == 1 {
					d := a.Get("path").String()
					if q.Op == "direct" || !validDir(d) || d == "/" {
						fail("無法取得分享子資料夾")
					}
					visit(d, rel, depth+1)
					continue
				}
				size := a.Get("size")
				if !numeric.MatchString(size.String()) || size.Int() < 0 {
					fail("無法確認分享檔案大小")
				}
				parent := dir
				if parent == "" {
					parent = "/"
				}
				digest := a.Get("md5").String()
				if !validHash(digest) {
					digest = ""
				}
				stamp := a.Get("server_mtime").Int()
				files = append(files, Node{Rel: rel, Fid: id, Remote: parent, Size: size.Int(), Stamp: stamp, Digest: digest})
				if q.Op == "direct" {
					return
				}
			}
			if q.Op == "list" && len(files) > 0 {
				send(M{"kind": "count", "bytes": len(files)})
			}
			if len(items) == 0 || len(items) < 100 && !j.Get("has_more").Bool() {
				if j.Get("has_more").Bool() || int64(count) < j.Get("total").Int() {
					fail("分享清單不完整，請重試")
				}
				return
			}
		}
		fail("分享清單過長，請拆分分享")
	}
	if q.Op == "direct" && q.Remote != "/" {
		visit(q.Remote, "", 0)
	} else {
		visit("", "", 0)
	}
	return files
}

func shareLink(ctx context.Context, p *b.BaiduPCS, q req, t map[string]string) string {
	params := url.Values{"app_id": {"250528"}, "channel": {"chunlei"}, "clienttype": {"0"}, "web": {"1"}, "fields": {"sign,timestamp"}, "surl": {q.Id[1:]}}
	conf := shareJSON(ctx, p, q, "https://pan.baidu.com/share/tplconfig?"+params.Encode(), nil)
	sign, stamp := conf.Get("data.sign").String(), conf.Get("data.timestamp").String()
	key, err := url.PathUnescape(t["randsk"])
	if err != nil || key == "" || sign == "" || !numeric.MatchString(stamp) || !numeric.MatchString(t["shareid"]) || !numeric.MatchString(t["share_uk"]) {
		fail("無法確認直接下載權限，未轉存。請重新登入或改選「轉存後選檔」。")
	}
	extra, err := json.Marshal(map[string]string{"sekey": key})
	check(err)
	args := url.Values{"app_id": {"250528"}, "channel": {"chunlei"}, "clienttype": {"12"}, "web": {"1"}, "sign": {sign}, "timestamp": {stamp}}
	form := url.Values{"encrypt": {"0"}, "product": {"share"}, "type": {"nolimit"}, "primaryid": {t["shareid"]}, "uk": {t["share_uk"]}, "extra": {string(extra)}, "fid_list": {"[" + q.Fid + "]"}}
	reply := shareJSON(ctx, p, q, "https://pan.baidu.com/api/sharedownload?"+args.Encode(), form)
	rows := reply.Get("list").Array()
	if len(rows) != 1 || rows[0].Get("fs_id").Exists() && rows[0].Get("fs_id").String() != q.Fid {
		fail("百度未提供此檔案的直接下載連結，未轉存。可改選「轉存後選檔」。")
	}
	u, err := url.Parse(rows[0].Get("dlink").String())
	if err != nil || u.User != nil || !allowed(u.Hostname()) || u.Scheme != "https" || u.Port() != "" && u.Port() != "443" {
		fail("直接下載位置無效，未轉存。可改選「轉存後選檔」。")
	}
	return u.String()
}

func directFetch(ctx context.Context, p *b.BaiduPCS, q req) {
	if q.Size < 0 || !numeric.MatchString(q.Fid) || !validDir(q.Remote) || q.Digest != "" && !validHash(q.Digest) {
		fail("直接下載任務格式錯誤")
	}
	send(M{"kind": "phase", "text": "確認分享下載權限"})
	t := verify(p, q)
	rows := shareFiles(ctx, p, q, t)
	if len(rows) != 1 || rows[0].Rel != path.Base(q.Name) || rows[0].Size != q.Size || rows[0].Stamp != q.Stamp || !strings.EqualFold(q.Digest, rows[0].Digest) {
		fail("分享檔案已變動，請重新選取")
	}
	q.Feeds = nil
	q.CloudID = fmt.Sprintf("s%s.%s.%d", q.Id, q.Fid, q.Stamp)
	q.Key = fmt.Sprintf("%s:%d:%s", q.CloudID, q.Size, q.Digest)
	link := ""
	if q.Size > 0 {
		link = shareLink(ctx, p, q, t)
	}
	finishDownload(ctx, q, dataClient(p.GetClient().Jar), link, q.Digest, validHash(q.Digest))
}
