package main

import (
	"bufio"
	"encoding/json"
	"fmt"
	"log"
	"net"
	"os"
	"path/filepath"
	"strings"
)

type settings struct {
	Port    int `json:"controlPort"`
	HTTPS   int `json:"wifiPort"`
	Viewers int `json:"extraViewers"`
}

func loadSettings(path string) settings {
	f, e := os.Open(path)
	check(e)
	defer f.Close()
	var s settings
	d := json.NewDecoder(f)
	d.DisallowUnknownFields()
	check(d.Decode(&s))
	if s.Port < 1024 || s.Port > 65535 || s.HTTPS < 1024 || s.HTTPS > 65535 || s.Viewers < 1 || s.Viewers > 12 {
		log.Fatal("Check windows/settings.json")
	}
	return s
}
func classroom(setup bool) (string, string) {
	dir, e := os.UserConfigDir()
	check(e)
	if local := os.Getenv("LOCALAPPDATA"); local != "" {
		dir = local
	}
	dir = filepath.Join(dir, "StemP09")
	filename := filepath.Join(dir, "wifi.txt")
	if setup {
		check(os.MkdirAll(dir, 0700))
		ips, e := net.InterfaceAddrs()
		check(e)
		found := make(map[string]bool)
		fmt.Println("Choose the private IPv4 of this laptop on classroom Wi-Fi. No public or guest network.")
		for _, a := range ips {
			ip, _, e := net.ParseCIDR(a.String())
			if e == nil && private(ip.String()) {
				found[ip.String()] = true
				fmt.Println(" ", ip)
			}
		}
		fmt.Print("IPv4 (or OFF to return to loopback): ")
		scan := bufio.NewScanner(os.Stdin)
		if !scan.Scan() {
			log.Fatal("Cancelled")
		}
		ip := strings.TrimSpace(scan.Text())
		if strings.EqualFold(ip, "off") {
			check(os.WriteFile(filename, []byte("off"), 0600))
			fmt.Println("Local mode. See LAN.md to remove old certificates.")
			return "", ""
		}
		if !found[ip] {
			log.Fatal("Not a local private IPv4 address")
		}
		folder := filepath.Join(dir, ip)
		check(os.MkdirAll(folder, 0700))
		check(os.Chdir(folder))
		if _, e := os.Stat("lan.crt"); os.IsNotExist(e) {
			issue(ip)
		}
		verifyCert(ip, "lan.crt", "lan.key")
		check(os.WriteFile(filename, []byte(ip), 0600))
		fmt.Println("Certificates:", folder)
		fmt.Println("Protect lan.key. Have IT verify trust before pairing. Read LAN.md. Now run Mo-Trinh-Chieu.bat.")
		return ip, folder
	}
	data, e := os.ReadFile(filename)
	if os.IsNotExist(e) {
		return "", ""
	}
	check(e)
	ip := strings.TrimSpace(string(data))
	if ip == "off" {
		return "", ""
	}
	if !private(ip) {
		log.Fatal("Invalid settings. Run Cau-Hinh-WiFi.bat again.")
	}
	return ip, filepath.Join(dir, ip)
}
