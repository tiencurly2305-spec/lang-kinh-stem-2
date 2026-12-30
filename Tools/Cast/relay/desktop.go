package main

import (
	"bufio"
	"encoding/json"
	"fmt"
	"log"
	"net"
	"os"
	"path/filepath"
	"runtime"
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
		hotspots := map[string]hotspotAdapter{}
		if !auto {
			candidates := hotspotAdapters()
			for _, a := range candidates {
				if chosen, ok := selectHotspot(a.IP, candidates, nil); ok {
					hotspots[a.IP] = chosen
				}
			}
		}
		for _, a := range ips {
			ip, _, e := net.ParseCIDR(a.String())
			if e == nil && private(ip.String()) && (wifi == "" || wifi == ip.String()) {
				found[ip.String()] = true
				if _, ok := hotspots[ip.String()]; ok {
					fmt.Println(" ", ip, "· Hotspot Windows đã xác minh (chọn thủ công)")
				} else {
					fmt.Println(" ", ip)
				}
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
			fmt.Println("Đã tắt LAN. Xem LAN.md để gỡ chứng chỉ cũ.")
			return "", ""
		}
		if !found[ip] {
			log.Fatal("Địa chỉ IPv4 riêng không tồn tại trên laptop.")
		}
		if runtime.GOOS == "windows" && !auto {
			if _, ok := hotspots[ip]; !ok && !verifiedDesktopWifi(ip) {
				log.Fatal("Không xác minh được Wi-Fi hoặc hotspot riêng. Giữ cấu hình cũ.")
			}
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
		selection := ip
		if !auto && runtime.GOOS == "windows" {
			if _, ok := hotspots[ip]; !ok {
				selection = "wifi:" + ip
			}
		}
		if a, ok := hotspots[ip]; ok && !auto {
			selection = encodeHotspot(a)
		}
		check(os.WriteFile(filename, []byte(selection), 0600))
		fmt.Println("Thư mục chứng chỉ:", folder)
		fmt.Println("Giữ kín lan.key. Đối chiếu chứng chỉ theo LAN.md rồi chạy LangKinh-STEM-Desktop.exe.")
		return ip, folder
	}
	data, e := os.ReadFile(filename)
	if os.IsNotExist(e) {
		return "", ""
	}
	check(e)
	ip, hotspot, err := decodeDesktopSelection(strings.TrimSpace(string(data)))
	check(err)
	if ip == "" {
		return "", ""
	}
	if hotspot != nil {
		if _, ok := selectHotspot(ip, hotspotAdapters(), hotspot); !ok {
			fmt.Println("Hotspot không còn xác minh được; chỉ dùng nội bộ. Chạy Cau-Hinh-WiFi.bat.")
			return "", ""
		}
	}
	return ip, filepath.Join(dir, ip)
}
func autoDesktop(port int) (string, string) { return desktop(false, port, "auto") }

// Validate saved explicit choice again at startup. A legacy raw private IP
// is accepted only if it still matches the physical Wi-Fi check.
func verifiedDesktopLAN(ip, folder string) (bool, hotspotAdapter) {
	data, e := os.ReadFile(filepath.Join(filepath.Dir(folder), "wifi.txt"))
	if e != nil {
		return false, hotspotAdapter{}
	}
	savedIP, explicit, e := decodeDesktopSelection(strings.TrimSpace(string(data)))
	if e != nil || savedIP != ip {
		return false, hotspotAdapter{}
	}
	if explicit == nil {
		if !strings.HasPrefix(strings.TrimSpace(string(data)), "wifi:") && directAdapterActive() {
			fmt.Println("Phát hiện Wi-Fi Direct. Chạy Cau-Hinh-WiFi.bat để chọn đúng card.")
			return false, hotspotAdapter{}
		}
		return verifiedDesktopWifi(ip), hotspotAdapter{}
	}
	a, ok := selectHotspot(ip, hotspotAdapters(), explicit)
	return ok && liveHotspotAddress(a), a
}
