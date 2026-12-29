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
	h.do(t, 200, "/status", v["token"].(string), nil)
	lanPost(t, h, 410, glasses, "poll", s, b)
	h.do(t, 200, "/stop", v["token"].(string), nil)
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
