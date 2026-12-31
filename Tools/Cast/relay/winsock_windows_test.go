//go:build windows

package main

import (
	"net"
	"testing"
	"time"
)

// Actual Winsock socket options and packets. No wireless adapter required.
func TestWindowsBoundDiscovery(t *testing.T) {
	if conn, err := bindDiscovery(0, ":0"); err == nil {
		conn.Close()
		t.Fatal("accepted zero index")
	}
	var idx int
	ifaces, err := net.Interfaces()
	if err != nil {
		t.Fatal(err)
	}
	for _, nic := range ifaces {
		if nic.Flags&net.FlagLoopback == 0 {
			continue
		}
		ips, _ := nic.Addrs()
		for _, a := range ips {
			ip, _, _ := net.ParseCIDR(a.String())
			if ip.To4() != nil && ip.IsLoopback() {
				idx = nic.Index
			}
		}
	}
	if idx == 0 {
		t.Fatal("No IPv4 test interface")
	}
	server, err := bindDiscovery(idx, ":0")
	if err != nil {
		t.Fatal(err)
	}
	defer server.Close()
	client, err := net.DialUDP("udp4", nil, &net.UDPAddr{IP: net.IPv4(127, 0, 0, 1), Port: server.LocalAddr().(*net.UDPAddr).Port})
	if err != nil {
		t.Fatal(err)
	}
	defer client.Close()
	server.SetDeadline(time.Now().Add(3 * time.Second))
	client.SetDeadline(time.Now().Add(3 * time.Second))
	if _, err = client.Write([]byte("test")); err != nil {
		t.Fatal(err)
	}
	buf := make([]byte, 8)
	n, addr, err := server.ReadFromUDP(buf)
	if err != nil || string(buf[:n]) != "test" {
		t.Fatal("receive", err)
	}
	if _, err = server.WriteToUDP([]byte("ack"), addr); err != nil {
		t.Fatal("send", err)
	}
	n, err = client.Read(buf)
	if err != nil || string(buf[:n]) != "ack" {
		t.Fatal("reply", err)
	}
}
