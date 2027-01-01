package main

import (
	"bytes"
	"encoding/json"
	"image"
	"image/jpeg"
	"io"
	"net/http"
	"net/http/httptest"
	"strconv"
	"strings"
	"testing"
	"time"
)

// Same HTTPS routes as the headset. LAN addresses are fixtures, never device evidence.
func r42Request(ip, path, token string, raw []byte, seq string) *http.Request {
	q := httptest.NewRequest(http.MethodPost, "https://192.168.82.1:8797"+path, bytes.NewReader(raw))
	q.RemoteAddr = ip + ":3344"
	q.Header.Set("X-P09", "1")
	q.Header.Set("X-Cast", token)
	q.Header.Set("X-Seq", seq)
	return q
}
func r42Serve(h *hub, q *http.Request) *httptest.ResponseRecorder {
	w := httptest.NewRecorder()
	h.handler(false, q.Host).ServeHTTP(w, q)
	return w
}
func r42Photo(t *testing.T) []byte {
	var b bytes.Buffer
	if err := jpeg.Encode(&b, image.NewRGBA(image.Rect(0, 0, 160, 90)), nil); err != nil {
		t.Fatal(err)
	}
	return b.Bytes()
}
func r42Approve(t *testing.T) (*hub, string, string) {
	h, host, secret := classroomTest(t)
	p := lanPost(t, h, 200, glasses, "discover", secret, obj{"challenge": h.unified.challenge})
	h.do(t, 200, "/desktop/decision", host, obj{"id": p["request"], "decision": "accept", "model": "off"})
	result := lanPost(t, h, 200, glasses, "poll", secret, obj{"id": p["request"], "confirmed": true})
	return h, host, result["token"].(string)
}
func TestR42NoBodyBeforeConsent(t *testing.T) {
	h, host, s := classroomTest(t)
	p := lanPost(t, h, 200, glasses, "discover", s, obj{"challenge": h.unified.challenge})
	for _, step := range []string{"pending", "laptop-only", "rejected"} {
		if step != "pending" {
			decision := "accept"
			if step == "rejected" {
				decision = "reject"
			}
			h.do(t, 200, "/desktop/decision", host, obj{"id": p["request"], "decision": decision, "model": "off"})
		}
		body := bytes.NewReader(r42Photo(t))
		q := r42Request(glasses, "/frame", s, nil, "1")
		q.Body = io.NopCloser(body)
		if w := r42Serve(h, q); w.Code != 403 || body.Len() != int(body.Size()) || h.active.img != nil {
			t.Errorf("%s: must reject before reading upload", step)
		}
		h.do(t, 403, "/invite", host, nil)
	}
}
func TestR42GuestScopeAndInviteBudget(t *testing.T) {
	h, host, _ := r42Approve(t)
	issued := h.do(t, 200, "/invite", host, nil)
	ticket := strings.Split(issued["url"].(string), "#v=")[1]
	b, _ := json.Marshal(obj{"code": ticket})
	var first string
	for i := 0; i < 3; i++ {
		addr := "192.168.82." + strconv.Itoa(41+i)
		w := r42Serve(h, r42Request(addr, "/join", "", b, ""))
		var v obj
		if w.Code != 200 || json.Unmarshal(w.Body.Bytes(), &v) != nil {
			t.Fatal("QR join")
		}
		if i == 0 {
			first = v["token"].(string)
		}
	}
	check := func(ip, path, token string, code int) {
		if w := r42Serve(h, r42Request(ip, path, token, b, "0")); w.Code != code {
			t.Errorf("%s status %d want %d", path, w.Code, code)
		}
	}
	check("192.168.82.41", "/status", first, 200)
	check("192.168.82.42", "/status", first, 403)
	check("192.168.82.42", "/latest", host, 403)
	check("192.168.82.44", "/join", "", 409)
	check("192.168.82.41", "/leave", first, 200)
	check("192.168.82.44", "/join", "", 410)
}
func TestR42InvalidFrameCannotRenewLease(t *testing.T) {
	h, _, token := r42Approve(t)
	last := time.Now().Add(-22 * time.Second)
	h.active.source.seen = last
	w := r42Serve(h, r42Request(glasses, "/frame", token, []byte("truncated"), "1"))
	if w.Code != 422 || !h.active.source.seen.Equal(last) || h.unified.issued == "" {
		t.Fatal("invalid JPEG consumed lost ACK or refreshed source lease")
	}
	h.sweep(time.Now().Add(4 * time.Second))
	if h.active != nil {
		t.Fatal("invalid upload prolonged session")
	}
}
func TestR42HostDepartureStopsClassroom(t *testing.T) {
	h, host, token := r42Approve(t)
	h.do(t, 200, "/leave", host, nil)
	if h.active != nil || h.unified.issued != "" {
		t.Fatal("source still live after host leave")
	}
	sourcePost(t, h, 410, "/status", token, glasses)
}

// TLS socket with an isolated test trust store. Only the peer addresses are
// fixtures. No certificate exceptions, hardware or LAN performance claims.
func TestR42TLSClassroom(t *testing.T) {
	h, host, secret := classroomTest(t)
	const authority = "192.168.82.1:8797"
	handler := h.handler(false, authority)
	srv := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.TLS == nil {
			t.Error("TLS required")
			return
		}
		r.RemoteAddr = r.Header.Get("Fixture-IP") + ":12345"
		handler.ServeHTTP(w, r)
	}))
	defer srv.Close()
	client := srv.Client()
	client.Timeout = 3 * time.Second
	post := func(ip, path, auth string, body []byte, seq string, want int) []byte {
		t.Helper()
		q, err := http.NewRequest("POST", srv.URL+path, bytes.NewReader(body))
		if err != nil {
			t.Fatal(err)
		}
		q.Host = authority
		q.Header.Set("Fixture-IP", ip)
		q.Header.Set("X-P09", "1")
		q.Header.Set("X-Cast", auth)
		q.Header.Set("X-Seq", seq)
		resp, err := client.Do(q)
		if err != nil {
			t.Fatal("request failed", path)
		}
		defer resp.Body.Close()
		out, err := io.ReadAll(resp.Body)
		if err != nil || resp.StatusCode != want || resp.Header.Get("Cache-Control") != "no-store" {
			t.Fatalf("%s status %d expected %d", path, resp.StatusCode, want)
		}
		return out
	}
	call := func(ip, path, auth string, args obj, want int) obj {
		b, _ := json.Marshal(args)
		out := post(ip, path, auth, b, "", want)
		var v obj
		if want == 200 && json.Unmarshal(out, &v) != nil {
			t.Fatalf("invalid reply %s", path)
		}
		return v
	}
	discover := obj{"device": "fixture", "challenge": h.unified.challenge}
	id := call(glasses, "/desktop/discover", secret, discover, 200)["request"]
	confirm := obj{"id": id, "confirmed": true}
	frame := r42Photo(t)
	if call(glasses, "/desktop/poll", secret, confirm, 200)["token"] != nil {
		t.Fatal("before laptop approval")
	}
	post(glasses, "/frame", secret, frame, "1", 403)
	h.do(t, 200, "/desktop/decision", host, obj{"id": id, "decision": "accept", "model": "off"})
	if call(glasses, "/desktop/poll", secret, obj{"id": id}, 200)["token"] != nil {
		t.Fatal("before headset approval")
	}
	post(glasses, "/frame", secret, frame, "1", 403)
	source := call(glasses, "/desktop/poll", secret, confirm, 200)["token"].(string)
	client.CloseIdleConnections()
	if call(glasses, "/desktop/poll", secret, confirm, 200)["token"] != source {
		t.Fatal("lost grant response")
	}
	post(glasses, "/frame", source, frame, "1", 200)
	call(glasses, "/desktop/poll", secret, confirm, 410)
	inv := h.do(t, 200, "/invite", host, nil)
	join := obj{"code": strings.Split(inv["url"].(string), "#v=")[1]}
	var guests [3]string
	ips := [3]string{"192.168.82.31", "192.168.82.32", "192.168.82.33"}
	for i, ip := range ips {
		guests[i] = call(ip, "/join", "", join, 200)["token"].(string)
	}
	call("192.168.82.34", "/join", "", join, 409)
	post(ips[0], "/frame", guests[0], frame, "2", 403)
	client.CloseIdleConnections()
	post(glasses, "/frame", source, frame, "3", 200)
	post(glasses, "/frame", source, frame, "2", 409)
	for i, ip := range ips {
		if !bytes.Equal(post(ip, "/latest", guests[i], nil, "1", 200), frame) {
			t.Fatal("wrong JPEG")
		}
		post(ip, "/latest", guests[i], nil, "3", 204)
	}
	if !bytes.Equal(req(h, true, "/latest", host, nil, "1").Body.Bytes(), frame) {
		t.Fatal("laptop")
	}
	h.do(t, 200, "/desktop/viewer-revoke", host, obj{"id": digest([]byte(guests[0]))[:16]})
	call(ips[0], "/status", guests[0], nil, 403)
	call(ips[0], "/join", "", join, 410)
	call(ips[1], "/status", guests[1], nil, 200)
	post(glasses, "/stop", source, nil, "", 200)
	post(ips[1], "/latest", guests[1], nil, "1", 410)
}

func TestR42WaitForLatest(t *testing.T) {
	for _, action := range []string{"publish", "revoke", "replace", "timeout"} {
		t.Run(action, func(t *testing.T) {
			h, host, token := r42Approve(t)
			invite := h.do(t, 200, "/invite", host, nil)
			g := h.do(t, 200, "/join", "", obj{"code": invite["code"]})["token"].(string)
			r := httptest.NewRequest("POST", "http://"+localAddr+"/latest", nil)
			r.RemoteAddr = "127.0.0.1:9911"
			r.Header.Set("X-Cast", g)
			r.Header.Set("X-P09", "1")
			r.Header.Set("X-Seq", "0")
			r.Header.Set("X-Frame-Wait", "1")
			done := make(chan *httptest.ResponseRecorder, 1)
			go func() { w := httptest.NewRecorder(); h.handler(true, localAddr).ServeHTTP(w, r); done <- w }()
			deadline := time.Now().Add(time.Second)
			for {
				h.Lock()
				waiting := h.active.frameReady != nil
				h.Unlock()
				if waiting {
					break
				}
				if time.Now().After(deadline) {
					t.Fatal("reader did not wait")
				}
				time.Sleep(time.Millisecond)
			}
			want := 204
			switch action {
			case "publish":
				want = 200
				if w := r42Serve(h, r42Request(glasses, "/frame", token, r42Photo(t), "9")); w.Code != 200 {
					t.Fatal("upload")
				}
			case "replace":
				want = 410
				h.do(t, 200, "/new", h.admin, obj{"kind": "unity", "mode": "jpeg"})
			case "revoke":
				want = 403
				h.do(t, 200, "/desktop/viewer-revoke", host, obj{"id": "all"})
			}
			select {
			case w := <-done:
				if w.Code != want || want == 200 && w.Header().Get("X-Seq") != "9" || want != 200 && w.Header().Get("Content-Type") == "image/jpeg" {
					t.Fatalf("unexpected frame status %d", w.Code)
				}
			case <-time.After(time.Second):
				t.Fatal("blocked reader")
			}
		})
	}
}
