package main

import (
	"context"
	"encoding/hex"
	"net"
	"strings"
	"time"
)

// Only reply to a solicited LAN probe. The public pin is a candidate,
// never a grant. A human compares the TLS-bound session on both screens.
func hexID(s string, n int) bool {
	if len(s) != n || strings.ToLower(s) != s {
		return false
	}
	_, e := hex.DecodeString(s)
	return e == nil
}
func comparison(pin, secret, id string) string {
	s := strings.ToUpper(digest([]byte(pin + "|" + secret + "|" + id)))
	return s[:4] + " " + s[4:8] + " " + s[8:12]
}
func deviceLabel(label string) string {
	var b strings.Builder
	for _, c := range label {
		if c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || strings.ContainsRune(" -_.", c) {
			b.WriteRune(c)
		}
		if b.Len() == 36 {
			break
		}
	}
	if s := strings.TrimSpace(b.String()); s != "" {
		return s
	}
	return "Kính Android"
}
func subnet(ip string) *net.IPNet {
	addrs, _ := net.InterfaceAddrs()
	for _, a := range addrs {
		if n, ok := a.(*net.IPNet); ok && n.IP.String() == ip && private(ip) {
			return n
		}
	}
	return nil
}
func (u *unifiedDesktop) nearby(ip string) bool {
	if u.network == nil || !private(ip) || ip == u.ip {
		return false
	}
	a := net.ParseIP(ip).To4()
	if !u.network.Contains(a) {
		return false
	}
	mask, bits := u.network.Mask.Size()
	if bits != 32 || mask < 8 || mask > 30 {
		return false
	}
	// Neither the subnet address nor directed broadcast identifies a unicast peer.
	first, last := true, true
	for i, v := range a {
		host := v &^ u.network.Mask[i]
		first = first && host == 0
		last = last && host == ^u.network.Mask[i]
	}
	return !first && !last
}
func (h *hub) beacon(probe, ip string) string {
	u := h.unified
	if !u.nearby(ip) || len(probe) != 37 || !strings.HasPrefix(probe, "LK53 ") || !hexID(probe[5:], 32) {
		return ""
	}
	h.Lock()
	defer h.Unlock()
	r := h.active
	if r == nil || r.kind != "unity" || r.source != nil || !time.Now().Before(r.expires) || u.challenge == "" {
		return ""
	}
	return probe + " " + u.pin + " " + u.challenge
}
func (h *hub) discover(ctx context.Context, conn *net.UDPConn) {
	defer conn.Close()
	b := make([]byte, 128)
	var next time.Time
	for ctx.Err() == nil {
		conn.SetReadDeadline(time.Now().Add(time.Second))
		n, addr, e := conn.ReadFromUDP(b)
		if e != nil {
			if ne, ok := e.(net.Error); ok && ne.Timeout() {
				continue
			}
			return
		}
		if time.Now().Before(next) {
			continue
		}
		if ans := h.beacon(string(b[:n]), addr.IP.String()); ans != "" {
			next = time.Now().Add(100 * time.Millisecond)
			conn.WriteToUDP([]byte(ans), addr)
		}
	}
}
