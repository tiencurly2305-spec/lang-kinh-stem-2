//go:build !windows
package main
import "os/exec"
func concealChild(cmd *exec.Cmd){}
func verifiedDesktopWifi(ip string)bool{return false}

func onePrivateWiFi()string{return ""}
