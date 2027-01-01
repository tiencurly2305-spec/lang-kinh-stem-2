package main

import (
	"net/http"
	"strconv"
	"time"
)

// All session checks and channel changes take place under hub.Lock.
func (g *grant) allowedFrom(ip string, local, tls bool) bool {
	if g.role == "host" {
		return local
	}
	if g.peerIP != "" {
		return !local && tls && ip == g.peerIP
	}
	return true
}
func (h *hub) uploadPermission(token, ip string, local, tls bool) int {
	h.Lock()
	defer h.Unlock()
	h.sweep(time.Now())
	r := h.active
	if r == nil {
		return http.StatusGone
	}
	g := r.grants[token]
	if g == nil || g != r.source || r.mode != "jpeg" || !g.allowedFrom(ip, local, tls) {
		return http.StatusForbidden
	}
	return 0
}
func (h *hub) received(g *grant, now time.Time) {
	g.seen = now
	if h.unified != nil && g.role == "source" {
		h.unified.recovery = nil
		h.unified.issued = ""
	}
}
func (r *room) hasNewFrame(previous string, now time.Time) bool {
	return r.img != nil && now.Sub(r.last) <= 300*time.Millisecond && previous != strconv.FormatUint(r.seq, 10)
}
func (r *room) wakeReaders() {
	if r.frameReady != nil {
		close(r.frameReady)
		r.frameReady = nil
	}
}

// One notification per room, never a queue of frames per phone. Existing
// clients without X-Frame-Wait keep immediate 204. Always return with lock held.
func (h *hub) awaitJPEG(q *http.Request, r *room, token string, g *grant) int {
	if r.frameReady == nil {
		r.frameReady = make(chan struct{})
	}
	ready := r.frameReady
	h.Unlock()
	timer := time.NewTimer(160 * time.Millisecond)
	select {
	case <-ready:
	case <-timer.C:
	case <-q.Context().Done():
	}
	timer.Stop()
	h.Lock()
	h.sweep(time.Now())
	if h.active != r {
		return http.StatusGone
	}
	if r.grants[token] != g || r.mode != "jpeg" {
		return http.StatusForbidden
	}
	if q.Context().Err() != nil {
		return http.StatusRequestTimeout
	}
	return 0
}
