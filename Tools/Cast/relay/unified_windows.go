package main

import (
	"context"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"syscall"
	"time"
)

func concealChild(cmd *exec.Cmd) {
	cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true, CreationFlags: 0x08000000}
}

// A stored private address alone is not proof of a trusted Wi-Fi profile.
func privateAdapters() []string {
	ctx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
	defer cancel()
	ps := filepath.Join(os.Getenv("SystemRoot"), "System32", "WindowsPowerShell", "v1.0", "powershell.exe")
	script := "$ErrorActionPreference='Stop'; $n=Get-NetAdapter -Physical; $p=Get-NetConnectionProfile; $a=Get-NetIPAddress -AddressFamily IPv4; foreach($i in $n){if($i.Status -eq 'Up' -and [int]$i.NdisPhysicalMedium -in @(1,9) -and @($p | Where-Object {$_.InterfaceIndex -eq $i.ifIndex -and $_.NetworkCategory -eq 'Private'}).Count -eq 1){$a | Where-Object {$_.InterfaceIndex -eq $i.ifIndex -and $_.AddressState -eq 'Preferred' -and !$_.SkipAsSource} | ForEach-Object {$_.IPAddress}}}"
	cmd := exec.CommandContext(ctx, ps, "-NoProfile", "-NonInteractive", "-Command", script)
	concealChild(cmd)
	out, e := cmd.Output()
	if e != nil {
		return nil
	}
	var ips []string
	for _, s := range strings.Fields(string(out)) {
		if private(s) {
			ips = append(ips, s)
		}
	}
	return ips
}
func onePrivateWiFi() string {
	ips := privateAdapters()
	if len(ips) == 1 {
		return ips[0]
	}
	return ""
}
func verifiedDesktopWifi(ip string) bool {
	for _, s := range privateAdapters() {
		if ip == s {
			return true
		}
	}
	return false
}
