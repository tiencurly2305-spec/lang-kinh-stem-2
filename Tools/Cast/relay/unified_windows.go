package main

import (
	"context"
	"fmt"
	"golang.org/x/sys/windows"
	"math/bits"
	"net"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"syscall"
	"time"
	"unsafe"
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
	if len(ips) == 1 && !directAdapterActive() {
		return ips[0]
	}
	return ""
}
func verifiedDesktopWifi(ip string) bool {
	count := 0
	for _, s := range privateAdapters() {
		if ip == s {
			count++
		}
	}
	return count == 1
}

// Failure to enumerate is not evidence that auto-selection is unambiguous.
func directAdapterActive() bool {
	ctx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
	defer cancel()
	ps := filepath.Join(os.Getenv("SystemRoot"), "System32", "WindowsPowerShell", "v1.0", "powershell.exe")
	cmd := exec.CommandContext(ctx, ps, "-NoProfile", "-NonInteractive", "-Command", `$ErrorActionPreference='Stop'; @(Get-NetAdapter -IncludeHidden | Where-Object {$_.Status -eq 'Up' -and $_.HardwareInterface -eq $false -and $_.InterfaceDescription -match 'Wi-Fi Direct'}).Count`)
	concealChild(cmd)
	out, err := cmd.Output()
	return err != nil || strings.TrimSpace(string(out)) != "0"
}

// Query Windows ICS private connection metadata only; never enable/disable sharing.
// A missing Public/Private profile is common for the local hotspot interface.
// Accept only ICS private role or the narrow WinRT-On standard hotspot fallback,
// and Microsoft Wi-Fi Direct OS identity.
const hotspotInventoryScript = `
$ErrorActionPreference='Stop'
$n=@(Get-NetAdapter -IncludeHidden); $p=@(Get-NetConnectionProfile); $a=@(Get-NetIPAddress -AddressFamily IPv4)
$r=@(Get-NetRoute -AddressFamily IPv4)
$privateIds=@()
try {
  $sharing=New-Object -ComObject HNetCfg.HNetShare
  foreach($c in @($sharing.EnumEveryConnection)){
    if($null -eq $c){continue}
    $cfg=$sharing.INetSharingConfigurationForINetConnection($c)
    if($cfg.SharingEnabled -eq $true -and [int]$cfg.SharingConnectionType -eq 1){
      $props=$sharing.NetConnectionProps($c)
      if($null -eq $props -or $null -eq $props.Guid){throw 'Incomplete ICS private evidence'}
      $privateIds+=([Guid]$props.Guid).ToString('D')
    }
  }
} catch {
  # Fail closed on incomplete/ambiguous enumeration after private evidence.
  if($privateIds.Count -gt 0){throw}
  $privateIds=@()
}
# Some Windows 10 Mobile hotspot implementations do not expose the
# private virtual interface via legacy HNetShare. Use read-only WinRT
# state only for the single standard /24 virtual adapter, with a
# verified physical Private upstream. No password/SSID/client data.
$wifiDirect=@($n | Where-Object {$_.Status -eq 'Up' -and $_.HardwareInterface -eq $false -and [int]$_.NdisPhysicalMedium -in @(1,9) -and $_.InterfaceDescription -match '^Microsoft Wi-Fi Direct Virtual Adapter(?: #[0-9]+)?$'})
if($wifiDirect.Count -ne 1 -or $privateIds.Count -gt 1){return}
$standardHotspot=$false
if($privateIds.Count -eq 0 -and $wifiDirect.Count -eq 1){
  try {
    $networkInfo=[Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime]
    $upstream=$networkInfo::GetInternetConnectionProfile()
    if($null -ne $upstream -and $null -ne $upstream.NetworkAdapter){
      $upGuid=([Guid]$upstream.NetworkAdapter.NetworkAdapterId).ToString('D')
      $uplinks=@($n | Where-Object {$_.Status -eq 'Up' -and $_.HardwareInterface -eq $true -and ([Guid]$_.InterfaceGuid).ToString('D') -eq $upGuid})
      if($uplinks.Count -eq 1 -and @($p | Where-Object {$_.InterfaceIndex -eq $uplinks[0].ifIndex -and $_.NetworkCategory -eq 'Private'}).Count -eq 1){
        $targetGuid=([Guid]$wifiDirect[0].InterfaceGuid).ToString('D')
        $hostRecord=@($networkInfo::GetHostNames() | Where-Object {
          $_.CanonicalName -eq '192.168.137.1' -and $null -ne $_.IPInformation -and $null -ne $_.IPInformation.NetworkAdapter -and
          ([Guid]$_.IPInformation.NetworkAdapter.NetworkAdapterId).ToString('D') -eq $targetGuid
        })
        if($hostRecord.Count -eq 1){
          # The documented two-argument overload specifies the exact
          # private adapter, not merely the global tethering state.
          $manager=[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]::CreateFromConnectionProfile($upstream,$hostRecord[0].IPInformation.NetworkAdapter)
          $standardHotspot=($manager.TetheringOperationalState.ToString() -eq 'On')
        }
      }
    }
  } catch { $standardHotspot=$false }
}
foreach($i in $wifiDirect){
  $guid=([Guid]$i.InterfaceGuid).ToString('D')
  $icsVerified=@($privateIds | Where-Object {$_ -eq $guid}).Count -eq 1
  if(!$icsVerified -and !$standardHotspot){continue}
  if(@($p | Where-Object {$_.InterfaceIndex -eq $i.ifIndex -and $_.NetworkCategory -ne 'Private'}).Count -gt 0){continue}
  if(@($r | Where-Object {$_.InterfaceIndex -eq $i.ifIndex -and $_.DestinationPrefix -eq '0.0.0.0/0'}).Count -gt 0){continue}
  $ips=@($a | Where-Object {$_.InterfaceIndex -eq $i.ifIndex -and $_.AddressState -eq 'Preferred' -and !$_.SkipAsSource})
  if($ips.Count -ne 1 -or [int]$ips[0].PrefixLength -ne 24){continue}
  if(!$icsVerified -and $ips[0].IPAddress -ne '192.168.137.1'){continue}
  if(@($a | Where-Object {$_.IPAddress -eq $ips[0].IPAddress}).Count -ne 1){continue}
  '{0}|{1}|{2}|{3}' -f $guid,$ips[0].IPAddress,$ips[0].PrefixLength,$i.ifIndex
}
`

func hotspotAdapters() []hotspotAdapter {
	ctx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
	defer cancel()
	ps := filepath.Join(os.Getenv("SystemRoot"), "System32", "WindowsPowerShell", "v1.0", "powershell.exe")
	cmd := exec.CommandContext(ctx, ps, "-NoProfile", "-NonInteractive", "-Command", hotspotInventoryScript)
	concealChild(cmd)
	out, e := cmd.Output()
	if e != nil {
		return nil
	}
	return parseHotspotInventory(string(out))
}

// Keep the existing broadcast endpoint, but constrain the Winsock receive
// interface list BEFORE binding. Windows IP_IFLIST/IP_ADD_IFLIST: only packets
// arriving on the explicitly selected interface are delivered. UNICAST_IF
// also pins outgoing direct replies. Fail closed if these options are unavailable.
func listenHotspotDiscovery(index int) (*net.UDPConn, error) {
	return bindDiscovery(index, ":8798")
}
func bindDiscovery(index int, address string) (*net.UDPConn, error) {
	if index < 1 {
		return nil, fmt.Errorf("invalid hotspot interface")
	}
	lc := net.ListenConfig{Control: func(network, address string, c syscall.RawConn) error {
		const ipIfList = 28 // Winsock ws2ipdef.h
		const ipAddIfList = 29
		const ipUnicastIf = 31
		var sockErr error
		err := c.Control(func(fd uintptr) {
			s := syscall.Handle(fd)
			if sockErr = syscall.SetsockoptInt(s, syscall.IPPROTO_IP, ipIfList, 1); sockErr != nil {
				return
			}
			if sockErr = syscall.SetsockoptInt(s, syscall.IPPROTO_IP, ipAddIfList, index); sockErr != nil {
				return
			}
			// IP_UNICAST_IF takes the index in network byte order.
			sockErr = syscall.SetsockoptInt(s, syscall.IPPROTO_IP, ipUnicastIf, int(bits.ReverseBytes32(uint32(index))))
		})
		if err != nil {
			return err
		}
		return sockErr
	}}
	pc, err := lc.ListenPacket(context.Background(), "udp4", address)
	if err != nil {
		return nil, err
	}
	conn, ok := pc.(*net.UDPConn)
	if !ok {
		pc.Close()
		return nil, fmt.Errorf("invalid hotspot discovery socket")
	}
	return conn, nil
}

// The job belongs only to the private worker. Never attach the browser or an existing Ollama service.
func guardWorker(cmd *exec.Cmd) (func(), error) {
	job, err := windows.CreateJobObject(nil, nil)
	if err != nil {
		return nil, err
	}
	closeJob := func() { _ = windows.CloseHandle(job) }
	info := windows.JOBOBJECT_EXTENDED_LIMIT_INFORMATION{}
	info.BasicLimitInformation.LimitFlags = windows.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
	_, err = windows.SetInformationJobObject(job, windows.JobObjectExtendedLimitInformation, uintptr(unsafe.Pointer(&info)), uint32(unsafe.Sizeof(info)))
	if err != nil {
		closeJob()
		return nil, err
	}
	child, err := windows.OpenProcess(windows.PROCESS_SET_QUOTA|windows.PROCESS_TERMINATE, false, uint32(cmd.Process.Pid))
	if err != nil {
		closeJob()
		return nil, err
	}
	defer windows.CloseHandle(child)
	if err = windows.AssignProcessToJobObject(job, child); err != nil {
		closeJob()
		return nil, err
	}
	return closeJob, nil
}
