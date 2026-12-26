package main

import (
	"bytes"
	"context"
	"encoding/json"
	"io"
	"net/http"
	"strings"
	"testing"
)

func TestAccountOwner(t *testing.T) {
	var buf bytes.Buffer
	old := encoder
	defer func() { encoder = old }()
	encoder = json.NewEncoder(&buf)
	p := connect("BDUSS=demo; STOKEN=demo")
	p.GetClient().Client.Transport = ftransport(func(r *http.Request) (*http.Response, error) {
		data := "{\"quota\":100,\"used\":1}"
		if strings.HasSuffix(r.URL.Path, "/user/getinfo") {
			data = "{\"errno\":0,\"records\":[{\"uk\":123456789123456789}]}"
		}
		return &http.Response{Request: r, StatusCode: 200, Header: http.Header{}, ContentLength: int64(len(data)), Body: io.NopCloser(strings.NewReader(data))}, nil
	})
	startWith(context.Background(), req{Op: "check"}, p)
	if !strings.Contains(buf.String(), "\"owner\":\"123456789123456789\"") {
		t.Fatal(buf.String())
	}
}
