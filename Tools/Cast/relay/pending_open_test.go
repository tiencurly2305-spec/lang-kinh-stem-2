package main

import (
	"bytes"
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"testing"
	"time"
)

func TestAbandonedOpenHostLeaseExpiresWithoutStop(t *testing.T) {
	for _, kind := range []string{"unity", "sim"} {
		t.Run(kind, func(t *testing.T) {
			h := lab()
			a := h.do(t, 200, "/new", h.admin, obj{"kind": kind, "mode": "jpeg"})
			host := a["watch"].(string)
			// Model /new succeeding at the relay while its ACK and /stop
			// never reach the closing tab. No host status was received.
			now := time.Now()
			h.active.grants[host].seen = now.Add(-31 * time.Second)
			if h.active.source != nil {
				h.active.source.seen = now // source activity cannot renew host lease
			}
			h.sweep(now)
			if h.active != nil {
				t.Fatal("abandoned room retained after host lease expired")
			}
			h.do(t, 410, "/status", host, nil)
			h.do(t, 410, "/stop", host, nil)
			if kind == "unity" {
				h.do(t, 410, "/pair", "", obj{"code": a["pair"]})
			}
			b := h.do(t, 200, "/new", h.admin, obj{"kind": "unity", "mode": "jpeg"})
			h.do(t, 403, "/stop", host, nil)
			h.do(t, 200, "/status", b["watch"].(string), nil)
		})
	}
}

func TestCanceledNewDoesNotReplaceCurrentRoom(t *testing.T) {
	h := lab()
	a := h.do(t, 200, "/new", h.admin, obj{"kind": "unity", "mode": "jpeg"})
	current := h.active
	body, _ := json.Marshal(obj{"kind": "unity", "mode": "rtc"})
	ctx, cancel := context.WithCancel(context.Background())
	cancel() // client abandoned request before it could mutate the active room
	r := httptest.NewRequest("POST", "http://"+localAddr+"/new", bytes.NewReader(body)).WithContext(ctx)
	r.RemoteAddr = localAddr
	r.Header.Set("X-P09", "1")
	r.Header.Set("X-Cast", h.admin)
	w := httptest.NewRecorder()
	h.handler(true, localAddr).ServeHTTP(w, r)
	if w.Code != http.StatusRequestTimeout || h.active != current {
		t.Fatal("canceled /new replaced an active room")
	}
	h.do(t, 200, "/status", a["watch"].(string), nil)
}
