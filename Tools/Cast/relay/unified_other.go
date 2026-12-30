//go:build !windows

package main

import (
	"errors"
	"net"
	"os/exec"
)

func concealChild(cmd *exec.Cmd)         {}
func verifiedDesktopWifi(ip string) bool { return false }

func onePrivateWiFi() string { return "" }

func hotspotAdapters() []hotspotAdapter { return nil }
func listenHotspotDiscovery(index int) (*net.UDPConn, error) {
	return nil, errors.New("Windows hotspot unsupported")
}
