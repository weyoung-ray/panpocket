// PanPocket 1.6.0 RC1. Cloud edits never use local download paths.
package main

import (
	"context"
	b "github.com/qjfoidnh/BaiduPCS-Go/baidupcs"
	"path"
	"strings"
	"time"
)

func safeName(s string) bool {
	return segment(s) && len([]rune(s)) <= 255 && strings.TrimSpace(s) == s && !strings.HasSuffix(s, ".") && !strings.ContainsAny(s, "<>:\"*?|") && !strings.ContainsFunc(s, func(c rune) bool { return c < 32 || c == 127 })
}
func byName(list []Node) map[string]Node {
	names := map[string]Node{}
	for _, n := range list {
		names[n.Remote] = n
	}
	return names
}
func editCloud(ctx context.Context, p *b.BaiduPCS, q req) {
	if !q.Confirm || !validDir(q.Dir) || len(q.Items) < 1 || len(q.Items) > 100 {
		fail("請選取 1 至 100 個項目並確認操作")
	}
	target := q.Dir
	switch q.Op {
	case "trash":
	case "rename":
		if len(q.Items) != 1 || !safeName(q.Name) {
			fail("新名稱含有不支援的字元或長度不符")
		}
	case "relocate", "duplicate":
		target = q.Target
		if !validDir(target) || strings.EqualFold(target, q.Dir) {
			fail("請選擇其他資料夾")
		}
	default:
		fail("不支援的網盤操作")
	}
	var paths []string
	var changes []*b.CpMvJSON
	used := map[string]bool{}
	reserved := map[string]bool{}
	if q.Op != "trash" {
		for _, n := range entries(p, target) {
			if q.Op != "rename" || n.Fid != q.Items[0].Fid {
				reserved[strings.ToLower(n.Rel)] = true
			}
		}
	}
	// Re-read directly before writing. A stale screen must not operate on a replacement.
	current := byName(entries(p, q.Dir))
	for _, n := range q.Items {
		row, ok := current[n.Remote]
		if !ok || n != row || !child(q.Dir, n.Remote) || path.Dir(n.Remote) != q.Dir || used[n.Fid] || !numeric.MatchString(n.Fid) {
			fail("選取的項目已變更，請重新整理後再操作")
		}
		used[n.Fid] = true
		paths = append(paths, n.Remote)
		if q.Op == "trash" {
			continue
		}
		leaf := n.Rel
		if q.Op == "rename" {
			leaf = q.Name
		}
		if n.Folder && (strings.EqualFold(n.Remote, target) || child(strings.ToLower(n.Remote), strings.ToLower(target))) {
			fail("不能將資料夾放進自己或子資料夾")
		}
		if leaf == n.Rel && q.Op == "rename" {
			fail("請輸入不同的名稱")
		}
		if reserved[strings.ToLower(leaf)] {
			fail("目的地已有同名項目，請更名或選擇其他位置")
		}
		reserved[strings.ToLower(leaf)] = true
		to := path.Join(target, leaf)
		if !child(target, to) {
			fail("目標位置無效")
		}
		changes = append(changes, &b.CpMvJSON{From: n.Remote, To: to})
	}
	if ctx.Err() != nil {
		fail("已取消")
	}
	send(M{"kind": "editing"})
	// One submission only. Never replay a mutation after an ambiguous response.
	switch q.Op {
	case "trash":
		check(p.Remove(paths...))
	case "rename":
		check(p.Rename(paths[0], changes[0].To))
	case "relocate":
		check(p.Move(changes...))
	case "duplicate":
		check(p.Copy(changes...))
	}
	for _, ms := range []int{0, 450, 1250} {
		select {
		case <-ctx.Done():
			fail("請重新整理以確認變更")
		case <-time.After(time.Duration(ms) * time.Millisecond):
		}
		from := byName(entries(p, q.Dir))
		to := from
		if target != q.Dir {
			to = byName(entries(p, target))
		}
		verified := true
		for i, n := range q.Items {
			old, exists := from[n.Remote]
			if q.Op == "duplicate" {
				verified = verified && exists && old.Fid == n.Fid
			} else {
				verified = verified && !exists
			}
			if q.Op == "trash" {
				continue
			}
			x, ok := to[changes[i].To]
			verified = verified && ok && x.Folder == n.Folder && (n.Folder || x.Size == n.Size)
			if q.Op != "duplicate" {
				verified = verified && x.Fid == n.Fid
			}
		}
		if verified {
			send(M{"kind": "edited"})
			return
		}
	}
	fail("尚未確認全部變更，請重新整理來源與目的地")
}
