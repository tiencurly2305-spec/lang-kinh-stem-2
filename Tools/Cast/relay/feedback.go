package main

import (
	"github.com/pion/webrtc/v4"
	"time"
)

// One current, bounded sample per viewer. Never retain a media URL or a
// device name. Browser-reported control RTT is not glass-to-glass latency.
type receiverSample struct {
	Width  int     `json:"width"`
	Height int     `json:"height"`
	FPS    float64 `json:"fps"`
	Mbps   float64 `json:"mbps"`
	Drops  int     `json:"drops"`
	RTT50  int     `json:"rtt50"`
	RTT95  int     `json:"rtt95"`
}

func (s *receiverSample) valid() bool {
	return s != nil && s.Width > 0 && s.Width <= 4096 && s.Height > 0 && s.Height <= 2160 && s.FPS >= 0 && s.FPS <= 240 && s.Mbps >= 0 && s.Mbps <= 1000 && s.Drops >= 0 && s.Drops <= 1000000 && s.RTT50 >= 0 && s.RTT50 <= s.RTT95 && s.RTT95 <= 60000
}
func (g *grant) feedback(id string, now time.Time) obj {
	v := obj{"id": id}
	if g.sample != nil && now.Sub(g.reported) < 4*time.Second {
		v["sample"] = g.sample
	}
	return v
}

// Reuse the existing source/host/guest grants, but retire all transports.
// In-flight old track callbacks check pointer identity before touching a room.
func (r *room) jpegFallback() {
	if r.mode == "jpeg" {
		return
	}
	r.mode = "jpeg"
	r.epoch++
	r.codec = webrtc.RTPCodecCapability{}
	r.ssrc = 0
	r.seq = 0
	r.last = time.Time{}
	r.img = nil
	for _, g := range r.grants {
		g.peer.close()
		g.peer = nil
		g.sample = nil
	}
}
