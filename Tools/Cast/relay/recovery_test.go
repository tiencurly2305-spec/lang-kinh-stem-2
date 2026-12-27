package main

import (
	"testing"
	"time"
)

// A publisher reconnect can complete before ReadRTP in the old goroutine returns.
func TestOldTrackCannotRetireNewTrack(t *testing.T) {
	h := lab()
	a := h.do(t, 200, "/new", h.admin, obj{"kind": "sim", "mode": "rtc"})
	r, host := h.active, a["watch"].(string)
	old, current := &peer{}, &peer{}
	r.source.peer = current
	r.last, r.ssrc, r.epoch, r.codec.MimeType = time.Now(), 27, 5, "video/H264"
	h.endTrack(r, r.source, old, 27)
	h.endTrack(r, r.source, current, 26)
	if h.do(t, 200, "/status", host, nil)["live"] != true {
		t.Fatal("stale EOF closed live track")
	}
	h.endTrack(r, r.source, current, 27)
	view := h.do(t, 200, "/status", host, nil)
	if view["live"] != false || view["codec"] != "" || view["paired"] != true || view["epoch"] != float64(5) {
		t.Fatal("track state not cleared or grant lost")
	}
}

func TestSixSourceInterruptionsKeepGrant(t *testing.T) {
	h := lab()
	h.do(t, 200, "/new", h.admin, obj{"kind": "sim", "mode": "jpeg"})
	invite := h.do(t, 200, "/invite", h.admin, nil)
	guest := h.do(t, 200, "/join", "", obj{"code": invite["code"]})["token"].(string)
	r := h.active
	start := time.Now()
	for i := 0; i < 6; i++ {
		r.img = []byte{byte(i)}
		r.seq++
		r.last = start
		for _, v := range r.grants {
			v.seen = start
		}
		start = start.Add(10 * time.Second)
		h.sweep(start)
		if h.active != r || r.img != nil || r.grants[guest] == nil || r.seq != uint64(i+1) {
			t.Fatalf("loop %d stale image or grant lost", i)
		}
	}
	h.sweep(start.Add(16 * time.Second))
	if h.active != nil {
		t.Fatal("source timeout did not end room")
	}
}
