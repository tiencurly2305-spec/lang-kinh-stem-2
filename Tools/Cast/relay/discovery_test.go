package main

import (
	"bytes"
	"encoding/json"
	"net"
	"net/http/httptest"
	"strings"
	"testing"
	"time"
)

func classroomTest(t *testing.T) (*hub, string, string) {
	h := lab()
	_, network, _ := net.ParseCIDR("192.168.82.0/24")
	h.unified = &unifiedDesktop{network: network, ip: "192.168.82.1", pin: strings.Repeat("a", 64)}
	host := h.do(t, 200, "/new", h.admin, obj{"kind": "unity", "mode": "rtc"})["watch"].(string)
	return h, host, strings.Repeat("b", 64)
}
func lanPost(t *testing.T, h *hub, want int, ip, path, secret string, b obj) obj {
	t.Helper()
	data, _ := json.Marshal(b)
	req := httptest.NewRequest("POST", "https://192.168.82.1:8797/desktop/"+path, bytes.NewReader(data))
	req.RemoteAddr = ip + ":45678"
	req.Header.Set("X-Cast", secret)
	req.Header.Set("X-P09", "1")
	w := httptest.NewRecorder()
	h.handler(false, req.Host).ServeHTTP(w, req)
	if w.Code != want {
		t.Fatalf("%s got %d want %d", path, w.Code, want)
	}
	var v obj
	if want == 200 && json.Unmarshal(w.Body.Bytes(), &v) != nil {
		t.Fatal("invalid JSON")
	}
	return v
}

const glasses = "192.168.82.23"

func TestDiscoveryNoCode(t *testing.T) {
	h, host, s := classroomTest(t)
	u := h.unified
	probe := "LK53 " + strings.Repeat("f", 32)
	if h.beacon(probe, glasses) != probe+" "+u.pin+" "+u.challenge || h.beacon(probe, "10.0.0.2") != "" || h.beacon(probe+"!", glasses) != "" {
		t.Fatal("probe")
	}
	body := obj{"device": "HONOR <BRN>", "challenge": u.challenge, "aura": true}
	h.do(t, 403, "/desktop/discover", s, body)
	lanPost(t, h, 403, "10.0.0.2", "discover", s, body)
	lanPost(t, h, 403, glasses, "discover", s, obj{"challenge": "old"})
	id := lanPost(t, h, 200, glasses, "discover", s, body)["request"].(string)
	if lanPost(t, h, 200, glasses, "discover", s, body)["request"] != id {
		t.Fatal("retry")
	}
	v := h.do(t, 200, "/desktop/status", host, nil)
	if v["device"] != "HONOR BRN" || v["mark"] != comparison(u.pin, s, id) || v["mark"] == comparison(s, s, id) {
		t.Fatal("comparison")
	}
	b := obj{"id": id, "confirmed": true}
	lanPost(t, h, 410, glasses, "poll", id, b)
	lanPost(t, h, 410, "192.168.82.24", "poll", s, b)
	if lanPost(t, h, 200, glasses, "poll", s, b)["status"] != "pending" {
		t.Fatal("before approval")
	}
	h.do(t, 200, "/desktop/decision", host, obj{"id": id, "decision": "accept", "model": "off"})
	if h.do(t, 200, "/desktop/status", host, nil)["waitingHeadset"] != true {
		t.Fatal("lost comparison during confirmation")
	}
	if lanPost(t, h, 200, glasses, "poll", s, obj{"id": id})["token"] != nil || h.active.source != nil {
		t.Fatal("before confirmation")
	}
	v = lanPost(t, h, 200, glasses, "poll", s, b)
	if v["mode"] != "jpeg" || v["auraRequested"] != false || v["token"] == nil {
		t.Fatal("fallback or consent")
	}
	if lanPost(t, h, 200, glasses, "poll", s, b)["token"] != v["token"] {
		t.Fatal("lost ACK")
	}
	h.do(t, 403, "/status", v["token"].(string), nil)
	sourcePost(t, h, 200, "/status", v["token"].(string), glasses)
	lanPost(t, h, 410, glasses, "poll", s, b)
	sourcePost(t, h, 200, "/stop", v["token"].(string), glasses)
	if h.beacon(probe, glasses) != "" {
		t.Fatal("advertising after stop")
	}
}
func TestDiscoveryRevocation(t *testing.T) {
	h, host, s := classroomTest(t)
	for _, action := range []string{"cancel", "expire", "reject", "restart", "rtc"} {
		body := obj{"challenge": h.unified.challenge, "rtc": true}
		id := lanPost(t, h, 200, glasses, "discover", s, body)["request"]
		b := obj{"id": id, "confirmed": true}
		switch action {
		case "cancel":
			lanPost(t, h, 200, glasses, "cancel", s, b)
		case "expire":
			h.unified.pending.until = time.Now().Add(-time.Second)
		case "reject":
			h.do(t, 200, "/desktop/decision", host, obj{"id": id, "decision": "reject", "model": "off"})
			if lanPost(t, h, 200, glasses, "poll", s, b)["status"] != "rejected" {
				t.Fatal("reject")
			}
		case "restart":
			host = h.do(t, 200, "/new", h.admin, obj{"kind": "unity", "mode": "rtc"})["watch"].(string)
			lanPost(t, h, 403, glasses, "discover", s, body)
		case "rtc":
			h.do(t, 200, "/desktop/decision", host, obj{"id": id, "decision": "accept", "model": "off"})
			if lanPost(t, h, 200, glasses, "poll", s, b)["mode"] != "rtc" {
				t.Fatal("RTC")
			}
			lanPost(t, h, 200, glasses, "cancel", s, b)
		}
		lanPost(t, h, 410, glasses, "poll", s, b)
		if h.active != nil && h.active.source != nil {
			t.Fatal("stale grant")
		}
	}
}

func sourcePost(t *testing.T, h *hub, want int, path, token, ip string) {
	t.Helper()
	r := httptest.NewRequest("POST", "https://192.168.82.1:8797"+path, strings.NewReader("{}"))
	r.RemoteAddr = ip + ":9941"
	r.Header.Set("X-P09", "1")
	r.Header.Set("X-Cast", token)
	w := httptest.NewRecorder()
	h.handler(false, r.Host).ServeHTTP(w, r)
	if w.Code != want {
		t.Fatalf("%s got %d want %d", path, w.Code, want)
	}
}
func TestV26Downgrade(t *testing.T) {
	h, host, s := classroomTest(t)
	id := lanPost(t, h, 200, glasses, "discover", s, obj{"rtc": true, "challenge": h.unified.challenge})["request"]
	h.do(t, 200, "/desktop/decision", host, obj{"id": id, "decision": "accept", "model": "off"})
	src := lanPost(t, h, 200, glasses, "poll", s, obj{"id": id, "confirmed": true})["token"].(string)
	sourcePost(t, h, 403, "/status", src, "192.168.82.24")
	code := h.do(t, 200, "/invite", host, nil)["code"]
	guests := []string{}
	for i := 0; i < 3; i++ {
		guests = append(guests, h.do(t, 200, "/join", "", obj{"code": code})["token"].(string))
	}
	h.do(t, 403, "/desktop/jpeg", guests[0], nil)
	h.do(t, 403, "/desktop/jpeg", host, nil)
	h.active.seq = 99
	h.active.last = time.Now()
	for i := 0; i < 2; i++ {
		sourcePost(t, h, 200, "/desktop/jpeg", src, glasses)
	}
	if h.active.epoch != 1 || h.active.seq != 0 || !h.active.last.IsZero() {
		t.Fatal("stale epoch")
	}
	for _, tk := range guests {
		if h.do(t, 200, "/status", tk, nil)["mode"] != "jpeg" {
			t.Fatal("guest lost")
		}
	}
	h.do(t, 200, "/stop", host, nil)
	sourcePost(t, h, 403, "/desktop/jpeg", src, glasses)
}
func TestV26Feedback(t *testing.T) {
	h, host, _ := classroomTest(t)
	h.active.add("source")
	code := h.do(t, 200, "/invite", host, nil)["code"]
	v := h.do(t, 200, "/join", "", obj{"code": code})
	k := v["token"].(string)
	st := func() obj { return h.do(t, 200, "/desktop/status", host, nil)["viewers"].([]any)[0].(map[string]any) }
	if v["viewer"] != st()["id"].(string)[:6] {
		t.Fatal("viewer label")
	}
	h.do(t, 200, "/status", k, obj{"receiver": obj{"width": 2560, "height": 1440, "rtt50": 22, "rtt95": 2}})
	if st()["sample"] != nil {
		t.Fatal("invalid sample")
	}
	h.do(t, 200, "/status", k, obj{"receiver": obj{"width": 1920, "height": 1080, "fps": 29.5, "rtt50": 12, "rtt95": 20}})
	if st()["sample"] == nil {
		t.Fatal("missing sample")
	}
	h.active.grants[k].reported = time.Now().Add(-5 * time.Second)
	if st()["sample"] != nil {
		t.Fatal("stale sample")
	}
	h.do(t, 200, "/desktop/viewer-revoke", host, obj{"id": st()["id"]})
	h.do(t, 410, "/join", "", obj{"code": code})
}
func TestV26WithdrawBeforeConfirmation(t *testing.T) {
	h, host, s := classroomTest(t)
	id := lanPost(t, h, 200, glasses, "discover", s, obj{"challenge": h.unified.challenge})["request"]
	for _, action := range []string{"accept", "reject"} {
		h.do(t, 200, "/desktop/decision", host, obj{"id": id, "decision": action, "model": "off"})
	}
	v := lanPost(t, h, 200, glasses, "poll", s, obj{"id": id, "confirmed": true})
	if v["status"] != "rejected" || h.active.source != nil {
		t.Fatal("withdrawn trust")
	}
}
