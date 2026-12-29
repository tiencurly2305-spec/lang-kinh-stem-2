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
	"time"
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
	if setup {
		return configure(8797, "")
	}
	return desktop(false, 8797, "")
}
func configure(port int, wifi string) (string, string) { return desktop(true, port, wifi) }
func desktop(setup bool, port int, wifi string) (string, string) {
	dir, e := os.UserConfigDir()
	check(e)
	if local := os.Getenv("LOCALAPPDATA"); local != "" {
		dir = local
	}
	dir = filepath.Join(dir, "StemP09")
	filename := filepath.Join(dir, "wifi.txt")
	auto := !setup && wifi == "auto"
	if auto {
		if _, err := os.Stat(filename); os.IsNotExist(err) {
			wifi = onePrivateWiFi()
			setup = wifi != ""
		}
	}
	if setup {
		check(os.MkdirAll(dir, 0700))
		ips, e := net.InterfaceAddrs()
		check(e)
		found := make(map[string]bool)
		fmt.Println("Wi-Fi lớp học riêng · IPv4 của laptop")
		for _, a := range ips {
			ip, _, e := net.ParseCIDR(a.String())
			if e == nil && private(ip.String()) && (wifi == "" || wifi == ip.String()) {
				found[ip.String()] = true
				fmt.Println(" ", ip)
			}
		}
		ip := wifi
		if !auto {
			fmt.Print("IPv4 (OFF để dùng nội bộ): ")
			scan := bufio.NewScanner(os.Stdin)
			if !scan.Scan() {
				log.Fatal("Đã hủy")
			}
			ip = strings.TrimSpace(scan.Text())
		}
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
		cwd, e := os.Getwd()
		check(e)
		check(os.Chdir(folder))
		defer func() { check(os.Chdir(cwd)) }()
		if _, e := os.Stat("lan.crt"); os.IsNotExist(e) {
			issue(ip)
		}
		_, id, e := inspectLAN(ip, port, "lan.crt", "lan.key", time.Now())
		check(e)
		check(checkPin(folder, id, true))
		fmt.Println("Danh tính TLS hết hạn UTC:", id.ExpiresUTC)
		check(os.WriteFile(filename, []byte(ip), 0600))
		fmt.Println("Certificates:", folder)
		fmt.Println("Protect lan.key. Have IT verify trust before pairing. Read LAN.md. Run LangKinh-STEM-Desktop.exe.")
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
func autoDesktop(port int) (string, string) { return desktop(false, port, "auto") }
