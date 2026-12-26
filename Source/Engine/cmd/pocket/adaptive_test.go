package main

import (
	"bufio"
	"bytes"
	"context"
	"fmt"
	"io"
	"net/http"
	"os"
	"strings"
	"sync/atomic"
	"testing"
	"time"
)

func TestLiveTuning(t *testing.T) {
	data := bytes.Repeat([]byte("Testing-adjustment-中"), 2300000)
	var high, secondary atomic.Bool
	var active atomic.Int64
	q := req{CloudID: "456", Key: "456:test", Threads: 1, Limit: 1024, Span: 1, Dest: t.TempDir() + "/a", Size: int64(len(data)), Settings: make(chan tune, 1), Feeds: []string{"https://a.invalid", "https://b.invalid"}}
	c := &http.Client{Transport: ftransport(func(r *http.Request) (*http.Response, error) {
		var a, b int
		fmt.Sscanf(r.Header.Get("Range"), "bytes=%d-%d", &a, &b)
		if r.URL.Host == "b.invalid" {
			secondary.Store(true)
		}
		if active.Add(1) >= 4 {
			high.Store(true)
		}
		time.Sleep(time.Millisecond * 10)
		active.Add(-1)
		return &http.Response{StatusCode: 206, ContentLength: int64(b - a + 1), Header: http.Header{"Content-Range": []string{fmt.Sprintf("bytes %d-%d/%d", a, b, len(data))}}, Body: io.NopCloser(slow{bytes.NewReader(data[a : b+1])})}, nil
	})}
	ctx, stop := context.WithTimeout(context.Background(), 5*time.Second)
	defer stop()
	go func() {
		time.Sleep(75 * time.Millisecond)
		q.Settings <- tune{Threads: 6, Span: 2}
		time.Sleep(70 * time.Millisecond)
		q.Settings <- tune{Threads: 1, Span: 4, Limit: 1024}
		time.Sleep(45 * time.Millisecond)
		q.Settings <- tune{Threads: 8, Span: 4}
	}()
	if e := download(ctx, q, c, ""); e != nil {
		t.Fatal(e)
	}
	got, e := os.ReadFile(q.Dest + ".partial")
	if e != nil || !bytes.Equal(data, got) || !high.Load() || !secondary.Load() {
		t.Fatal("tuning or bytes")
	}
}
func TestControl(t *testing.T) {
	in := bufio.NewReader(strings.NewReader("invalid\n{\"Threads\":4,\"Span\":4}\n{\"Threads\":12,\"Smart\":true,\"Limit\":8192,\"Span\":2}\npause\n"))
	ch := make(chan tune, 1)
	ended := false
	readControls(in, ch, func() { ended = true })
	x := <-ch
	if x.Threads != 12 || !x.Smart || x.Limit != 8192 || x.Span != 2 || !ended {
		t.Fatal(x)
	}
	if target(x, 6, 110, 100, false) != 8 || target(x, 8, 60, 110, false) != 7 || target(x, 6, 100, 100, true) != 4 {
		t.Fatal("adaptive decisions")
	}
}
func TestNodeRetry(t *testing.T) {
	var calls atomic.Int64
	q := req{CloudID: "456", Key: "456:test", Threads: 1, Dest: t.TempDir() + "/a", Size: 6, Feeds: []string{"https://a.invalid", "https://b.invalid"}}
	c := &http.Client{Transport: ftransport(func(r *http.Request) (*http.Response, error) {
		calls.Add(1)
		if r.URL.Host == "a.invalid" {
			return nil, io.ErrUnexpectedEOF
		}
		return &http.Response{StatusCode: 206, ContentLength: 6, Header: http.Header{"Content-Range": []string{"bytes 0-5/6"}}, Body: io.NopCloser(strings.NewReader("abcdef"))}, nil
	})}
	if e := download(context.Background(), q, c, ""); e != nil || calls.Load() != 2 {
		t.Fatal("node retry", e, calls.Load())
	}
	q.Key = "789:test"
	q.Adopt = true
	if download(context.Background(), q, c, "") == nil {
		t.Fatal("wrong key accepted")
	}
	got, _ := os.ReadFile(q.Dest + ".partial")
	if string(got) != "abcdef" {
		t.Fatal("corrupt")
	}
}
