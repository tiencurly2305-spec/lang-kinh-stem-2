package main

import (
	"bytes"
	"crypto/tls"
	"crypto/x509"
	"encoding/json"
	"image"
	"image/jpeg"
	"net"
	"net/http"
	"net/http/httptest"
	"os"
	"strings"
	"testing"
	"time"
)

const localAddr = "127.0.0.1:8796"

func lab() *hub {
	return &hub{admin: key(), base: "http://" + localAddr, max: 3, failures: map[string]tries{}}
}
func req(h *hub, local bool, path, tok string, b []byte, seq string) *httptest.ResponseRecorder {
	r := httptest.NewRequest("POST", "http://"+localAddr+path, bytes.NewReader(b))
	r.RemoteAddr = "127.0.0.1:9812"
	r.Header.Set("X-P09", "1")
	r.Header.Set("X-Cast", tok)
	r.Header.Set("X-Seq", seq)
	w := httptest.NewRecorder()
	h.handler(local, localAddr).ServeHTTP(w, r)
	return w
}
func (h *hub) do(t *testing.T, want int, path, tok string, b obj) obj {
	t.Helper()
	data, _ := json.Marshal(b)
	w := req(h, true, path, tok, data, "")
	if w.Code != want {
		t.Fatalf("%s got %d want %d", path, w.Code, want)
	}
	v := obj{}
	if want == 200 && json.Unmarshal(w.Body.Bytes(), &v) != nil {
		t.Fatal("reply")
	}
	return v
}
func TestRolesTTLAndRevoke(t *testing.T) {
	h := lab()
	h.do(t, 403, "/new", "", obj{})
	if req(h, false, "/new", h.admin, nil, "").Code != 403 {
		t.Fatal("LAN control")
	}
	a := h.do(t, 200, "/new", h.admin, obj{"kind": "unity", "mode": "jpeg"})
	v := h.do(t, 200, "/invite", h.admin, nil)
	if !strings.HasPrefix(v["qr"].(string), "data:image/png") || v["code"] == a["pair"] {
		t.Fatal("invite")
	}
	h.do(t, 403, "/pair", "", obj{"code": v["code"]})
	h.do(t, 403, "/join", "", obj{"code": "wrong"})
	s := h.do(t, 200, "/pair", "", obj{"code": a["pair"]})["token"].(string)
	h.do(t, 403, "/pair", "", obj{"code": a["pair"]})
	g := h.do(t, 200, "/join", "", obj{"code": v["code"]})["token"].(string)
	for _, p := range []string{"/stop", "/invite", "/pair-code", "/frame", "/new"} {
		h.do(t, 403, p, g, nil)
	}
	h.do(t, 403, "/latest", s, nil)
	h.active.inviteEnd = time.Now().Add(-time.Second)
	h.do(t, 410, "/join", "", obj{"code": v["code"]})
	h.do(t, 200, "/status", g, nil)
	h.do(t, 200, "/stop", s, nil)
	h.do(t, 410, "/status", g, nil)
	h.do(t, 410, "/latest", a["watch"].(string), nil)
}
func TestSlowViewerAndExpiry(t *testing.T) {
	h := lab()
	a := h.do(t, 200, "/new", h.admin, obj{"kind": "sim", "mode": "rtc"})
	rules := obj{"code": h.do(t, 200, "/invite", h.admin, nil)["code"]}
	var ids []string
	for i := 0; i < 3; i++ {
		ids = append(ids, h.do(t, 200, "/join", "", rules)["token"].(string))
	}
	h.do(t, 409, "/join", "", rules)
	h.do(t, 200, "/leave", ids[0], nil)
	h.active.grants[ids[1]].seen = time.Now().Add(-24 * time.Second)
	if h.do(t, 200, "/status", ids[2], nil)["count"] != float64(1) {
		t.Fatal("viewer cleanup")
	}
	h.do(t, 403, "/status", ids[1], nil)
	h.active.grants[a["watch"].(string)].seen = time.Now().Add(-31 * time.Second)
	h.do(t, 410, "/status", ids[2], nil)
	h.do(t, 200, "/new", h.admin, obj{"kind": "sim", "mode": "rtc"})
	h.active.source.seen = time.Now().Add(-26 * time.Second)
	h.sweep(time.Now())
	if h.active != nil {
		t.Fatal("source lost")
	}
	h.do(t, 200, "/new", h.admin, obj{"kind": "unity", "mode": "rtc"})
	h.active.expires = time.Now()
	h.sweep(time.Now())
	if h.active != nil {
		t.Fatal("expired")
	}
}
func TestLatestAndBackpressure(t *testing.T) {
	h := lab()
	a := h.do(t, 200, "/new", h.admin, obj{"kind": "sim", "mode": "jpeg"})
	s, v := a["source"].(string), a["watch"].(string)
	var buf bytes.Buffer
	jpeg.Encode(&buf, image.NewRGBA(image.Rect(0, 0, 160, 90)), nil)
	send := func(id string, b []byte, n int) {
		t.Helper()
		if req(h, true, "/frame", s, b, id).Code != n {
			t.Fatalf("seq %s want %d", id, n)
		}
	}
	send("1", nil, 422)
	send("1", buf.Bytes(), 200)
	send("4", buf.Bytes(), 200)
	send("2", buf.Bytes(), 409)
	send("4", buf.Bytes(), 409)
	send("5", make([]byte, 2<<20+1), 413)
	w := req(h, true, "/latest", v, nil, "1")
	if w.Code != 200 || w.Header().Get("X-Seq") != "4" || !bytes.Equal(w.Body.Bytes(), buf.Bytes()) {
		t.Fatal("latest")
	}
	if req(h, true, "/latest", v, nil, "4").Code != 204 {
		t.Fatal("duplicate")
	}
	h.active.last = time.Now().Add(-310 * time.Millisecond)
	if req(h, true, "/latest", v, nil, "1").Code != 204 {
		t.Fatal("old")
	}
	p := peer{queue: make(chan frame, 1)}
	for i := 0; i < 10000; i++ {
		p.put(frame{at: time.Unix(int64(i), 0)})
	}
	if len(p.queue) != 1 || (<-p.queue).at.Unix() != 9999 {
		t.Fatal("slow client")
	}
}
func TestPairExpiryAndThrottle(t *testing.T) {
	h := lab()
	a := h.do(t, 200, "/new", h.admin, obj{"kind": "unity", "mode": "rtc"})
	h.active.sourceEnd = time.Now()
	h.do(t, 403, "/pair", "", obj{"code": a["pair"]})
	for i := 1; i < 10; i++ {
		h.do(t, 403, "/pair", "", obj{"code": "expired"})
	}
	h.do(t, 429, "/pair", "", obj{})
}
func TestOnlyVideo(t *testing.T) {
	for _, sdp := range []string{"v=0\nm=audio 9", "v=0\nm=video 9\nm=audio 9", "v=0\nm=video 9\na=sendonly", "v=0\nm=video 9\na=recvonly\na=simulcast:x"} {
		if _, e := (&peer{}).answer(sdp, false); e == nil {
			t.Fatal("unexpected offer")
		}
	}
}
func TestLocalTLS(t *testing.T) {
	t.Chdir(t.TempDir())
	for _, ip := range []string{"0.0.0.0", "::", "127.0.0.1", "192.0.2.1"} {
		if private(ip) {
			t.Fatal("public")
		}
	}
	const ip = "192.168.1.7"
	issue(ip)
	verifyCert(ip, "lan.crt", "lan.key")
	root, _ := os.ReadFile("classroom-ca.crt")
	pool := x509.NewCertPool()
	if !pool.AppendCertsFromPEM(root) {
		t.Fatal("CA")
	}
	pair, e := tls.LoadX509KeyPair("lan.crt", "lan.key")
	if e != nil {
		t.Fatal(e)
	}
	h := lab()
	svr := httptest.NewUnstartedServer(h.handler(false, ip+":8797"))
	svr.TLS = &tls.Config{Certificates: []tls.Certificate{pair}, MinVersion: tls.VersionTLS12}
	svr.StartTLS()
	defer svr.Close()
	client := &http.Client{Transport: &http.Transport{TLSClientConfig: &tls.Config{RootCAs: pool, ServerName: ip}}, Timeout: 3 * time.Second}
	defer client.CloseIdleConnections()
	r, _ := http.NewRequest("GET", svr.URL+"/", nil)
	r.Host = net.JoinHostPort(ip, "8797")
	res, e := client.Do(r)
	if e != nil {
		t.Fatal(e)
	}
	defer res.Body.Close()
	if res.StatusCode != 200 || res.TLS == nil {
		t.Fatal("HTTPS")
	}
}

func TestDesktop(t *testing.T) {
	p := loadSettings("../windows/settings.json")
	if p.Port != 8796 || p.HTTPS != 8797 || p.Viewers != 3 {
		t.Fatal("unexpected launcher defaults")
	}
	tmp := t.TempDir()
	t.Setenv("LOCALAPPDATA", tmp)
	if s, _ := classroom(false); s != "" {
		t.Fatal("default must use loopback")
	}
	dir := tmp + "/StemP09"
	if e := os.Mkdir(dir, 0700); e != nil {
		t.Fatal(e)
	}
	if e := os.WriteFile(dir+"/wifi.txt", []byte("192.168.10.2"), 0600); e != nil {
		t.Fatal(e)
	}
	if s, _ := classroom(false); s != "192.168.10.2" {
		t.Fatal("Wi-Fi selection")
	}
	if e := os.WriteFile(dir+"/wifi.txt", []byte("off"), 0600); e != nil {
		t.Fatal(e)
	}
	if s, _ := classroom(false); s != "" {
		t.Fatal("off")
	}
}

func TestHostCommandsBoundToCurrentRoom(t *testing.T) {
	h := lab()
	first := h.do(t, 200, "/new", h.admin, obj{"kind": "unity", "mode": "jpeg"})
	old := first["watch"].(string)
	h.do(t, 200, "/pair-code", old, nil)
	invite := h.do(t, 200, "/invite", old, nil)
	guest := h.do(t, 200, "/join", "", obj{"code": invite["code"]})["token"].(string)
	for _, path := range []string{"/invite", "/pair-code", "/stop"} {
		h.do(t, 403, path, guest, nil)
		if req(h, false, path, old, nil, "").Code != 403 {
			t.Fatalf("LAN host control allowed: %s", path)
		}
	}
	second := h.do(t, 200, "/new", h.admin, obj{"kind": "unity", "mode": "rtc"})
	current := second["watch"].(string)
	for _, path := range []string{"/invite", "/pair-code", "/stop"} {
		h.do(t, 403, path, old, nil)
	}
	if h.active.pair != second["pair"] || h.active.invite != "" {
		t.Fatal("expired host mutated a replacement room")
	}
	h.do(t, 200, "/status", current, nil)
	h.do(t, 200, "/pair-code", current, nil)
	h.do(t, 200, "/invite", current, nil)
	h.do(t, 200, "/stop", current, nil)
	h.do(t, 410, "/status", current, nil)
}
