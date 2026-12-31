package main

import (
	"errors"
	"net"
	"regexp"
	"strconv"
	"strings"
)

// A hotspot is never auto-selected. A manual selection records its stable
// adapter GUID, address and prefix; a live Windows inventory must match them.
type hotspotAdapter struct {
	GUID   string
	IP     string
	Prefix int
	Index  int
}

const hotspotPrefix = "hotspot:"

var adapterGUID = regexp.MustCompile(`^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$`)

func validHotspot(a hotspotAdapter) bool {
	// Initial trial supports only a normal RFC1918 /24 hotspot subnet.
	if !adapterGUID.MatchString(a.GUID) || !private(a.IP) || a.Prefix != 24 || a.Index < 1 || uint64(a.Index) > 0x7fffffff {
		return false
	}
	ip := net.ParseIP(a.IP).To4()
	return ip[3] > 0 && ip[3] < 255
}

func encodeHotspot(a hotspotAdapter) string {
	return hotspotPrefix + a.IP + "|" + strings.ToLower(a.GUID) + "|" + strconv.Itoa(a.Prefix)
}

func decodeDesktopSelection(saved string) (string, *hotspotAdapter, error) {
	if !strings.HasPrefix(saved, hotspotPrefix) {
		if strings.HasPrefix(saved, "wifi:") {
			saved = strings.TrimPrefix(saved, "wifi:")
			if !private(saved) {
				return "", nil, errors.New("Invalid manual Wi-Fi")
			}
		}
		if saved == "off" {
			return "", nil, nil
		}
		if !private(saved) {
			return "", nil, errors.New("Invalid classroom IPv4 selection")
		}
		return saved, nil, nil
	}
	parts := strings.Split(strings.TrimPrefix(saved, hotspotPrefix), "|")
	if len(parts) != 3 {
		return "", nil, errors.New("Invalid hotspot selection")
	}
	prefix, err := strconv.Atoi(parts[2])
	if err != nil {
		return "", nil, err
	}
	// Index is deliberately not persisted. A current Windows inventory
	// supplies it; a saved GUID/address/prefix alone grants no access.
	a := hotspotAdapter{IP: parts[0], GUID: parts[1], Prefix: prefix, Index: 1}
	if !validHotspot(a) {
		return "", nil, errors.New("Invalid hotspot selection")
	}
	a.Index = 0
	return a.IP, &a, nil
}

func parseHotspotInventory(out string) []hotspotAdapter {
	var rows []hotspotAdapter
	for _, line := range strings.Split(strings.TrimSpace(out), "\n") {
		parts := strings.Split(strings.TrimSpace(line), "|")
		if len(parts) != 4 {
			continue
		}
		prefix, e1 := strconv.Atoi(parts[2])
		index, e2 := strconv.Atoi(parts[3])
		if e1 != nil || e2 != nil {
			continue
		}
		candidate := hotspotAdapter{GUID: parts[0], IP: parts[1], Prefix: prefix, Index: index}
		if validHotspot(candidate) {
			rows = append(rows, candidate)
		}
	}
	return rows
}

func selectHotspot(ip string, inventory []hotspotAdapter, saved *hotspotAdapter) (hotspotAdapter, bool) {
	var found hotspotAdapter
	count := 0
	for _, a := range inventory {
		if a.IP != ip || !validHotspot(a) {
			continue
		}
		found = a
		count++
	}
	if count != 1 || len(inventory) != 1 {
		return hotspotAdapter{}, false
	}
	if saved != nil && (saved.IP != found.IP || !strings.EqualFold(saved.GUID, found.GUID) || saved.Prefix != found.Prefix) {
		return hotspotAdapter{}, false
	}
	return found, true
}

func hotspotNetwork(a hotspotAdapter) *net.IPNet {
	if !validHotspot(a) {
		return nil
	}
	return &net.IPNet{IP: net.ParseIP(a.IP).To4(), Mask: net.CIDRMask(a.Prefix, 32)}
}

// Fast path between role probes. An old index alone is never enough.
func liveHotspotAddress(a hotspotAdapter) bool {
	if !validHotspot(a) {
		return false
	}
	iface, err := net.InterfaceByIndex(a.Index)
	if err != nil || iface.Flags&net.FlagUp == 0 {
		return false
	}
	ips, err := iface.Addrs()
	if err != nil {
		return false
	}
	count := 0
	for _, addr := range ips {
		ip, network, err := net.ParseCIDR(addr.String())
		if err != nil || ip.To4() == nil {
			continue
		}
		prefix, bits := network.Mask.Size()
		if bits == 32 && ip.String() == a.IP && prefix == a.Prefix {
			count++
		}
	}
	return count == 1
}
