package main

import (
	"net/http/httptest"
	"strings"
	"testing"
)

const sampleHotspotGUID = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"

func TestExplicitHotspotSelection(t *testing.T) {
	row := sampleHotspotGUID + "|192.168.137.1|24|18"
	rows := parseHotspotInventory(row + "\r\n" + "bad|8.8.8.8|24|8\n")
	if len(rows) != 1 {
		t.Fatalf("rows=%d", len(rows))
	}
	a, ok := selectHotspot("192.168.137.1", rows, nil)
	if !ok || a.Index != 18 {
		t.Fatal("manual hotspot candidate not found")
	}
	ip, record, err := decodeDesktopSelection(encodeHotspot(a))
	if err != nil || ip != a.IP || record == nil || record.Index != 0 {
		t.Fatal("saved hotspot not parsed")
	}
	if current, ok := selectHotspot(ip, rows, record); !ok || current.Index != 18 {
		t.Fatal("verified live identity rejected")
	}
	if _, ok := selectHotspot(ip, nil, record); ok {
		t.Fatal("accepted stale selection")
	}
	if _, ok := selectHotspot(ip, append(rows, rows...), record); ok {
		t.Fatal("accepted ambiguous adapter")
	}
	other := rows[0]
	other.GUID = "11111111-2222-3333-4444-555555555555"
	if _, ok := selectHotspot(ip, []hotspotAdapter{other}, record); ok {
		t.Fatal("accepted different GUID")
	}
	for _, bad := range []string{"hotspot:192.168.137.1|bad|24", "hotspot:8.8.8.8|" + sampleHotspotGUID + "|24", "hotspot:192.168.137.255|" + sampleHotspotGUID + "|24", "hotspot:192.168.137.1|" + sampleHotspotGUID + "|8"} {
		if _, _, err := decodeDesktopSelection(bad); err == nil {
			t.Fatal("accepted invalid record")
		}
	}
	if ip, rec, e := decodeDesktopSelection("192.168.0.55"); e != nil || rec != nil || ip != "192.168.0.55" {
		t.Fatal("legacy physical selection changed")
	}
	if ip, rec, e := decodeDesktopSelection("off"); e != nil || rec != nil || ip != "" {
		t.Fatal("off changed")
	}
}

func TestHotspotSubnetGate(t *testing.T) {
	a := hotspotAdapter{GUID: sampleHotspotGUID, IP: "192.168.137.1", Prefix: 24, Index: 18}
	h := lab()
	h.unified = &unifiedDesktop{network: hotspotNetwork(a), ip: a.IP, hotspotIndex: a.Index}
	for _, tc := range []struct {
		ip   string
		want int
	}{{"192.168.137.42", 200}, {"192.168.0.55", 403}, {"192.168.138.2", 403}, {"127.0.0.1", 403}, {"8.8.8.8", 403}} {
		req := httptest.NewRequest("GET", "https://192.168.137.1:8797/", nil)
		req.RemoteAddr = tc.ip + ":45678"
		w := httptest.NewRecorder()
		h.handler(false, req.Host).ServeHTTP(w, req)
		if w.Code != tc.want {
			t.Fatalf("%s got %d want %d", tc.ip, w.Code, tc.want)
		}
	}
	// Same-subnet discovery works only after a pending classroom room,
	// and returns a candidate identity rather than a transfer grant.
	h.unified.pin = strings.Repeat("a", 64)
	h.do(t, 200, "/new", h.admin, obj{"kind": "unity", "mode": "jpeg"})
	probe := "LK53 " + strings.Repeat("b", 32)
	if h.beacon(probe, "192.168.137.42") == "" || h.beacon(probe, "192.168.0.55") != "" {
		t.Fatal("discovery scope")
	}
}

func TestHotspotV261Isolation(t *testing.T) {
	a := hotspotAdapter{GUID: sampleHotspotGUID, IP: "192.168.137.1", Prefix: 24, Index: 18}
	b := a
	b.Index++
	b.IP = "192.168.0.55"
	if _, ok := selectHotspot(a.IP, []hotspotAdapter{a, b}, &a); ok {
		t.Fatal("ambiguous active interfaces")
	}
	net := &unifiedDesktop{network: hotspotNetwork(a), ip: a.IP}
	for _, v := range []string{"0", "1", "255"} {
		if net.nearby(strings.TrimSuffix(a.IP, "1") + v) {
			t.Fatal("invalid peer accepted")
		}
	}
	if ip, record, err := decodeDesktopSelection("wifi:" + b.IP); err != nil || ip != b.IP || record != nil {
		t.Fatal("explicit physical Wi-Fi")
	}
	if _, _, err := decodeDesktopSelection("wifi:off"); err == nil {
		t.Fatal("invalid marker")
	}
}
