# No trust-store, firewall or network changes. Refuse ambiguous interfaces.
$ErrorActionPreference = 'Stop'
function Select-ClassWifi($adapters, $profiles, $addresses) {
    $ips = @(foreach ($nic in $adapters) {
        if ($nic.Status -ne 'Up' -or [int]$nic.NdisPhysicalMedium -notin @(1,9)) { continue }
        $private = @($profiles | Where-Object { $_.InterfaceIndex -eq $nic.ifIndex -and $_.NetworkCategory -eq 'Private' })
        if ($private.Count -ne 1) { continue }
        foreach ($a in $addresses) {
            if ($a.InterfaceIndex -eq $nic.ifIndex -and $a.AddressState -eq 'Preferred' -and !$a.SkipAsSource -and
                $a.IPAddress -match '^(10\.|192\.168\.|172\.(1[6-9]|2[0-9]|3[01])\.)') { $a.IPAddress }
        }
    })
    if ($ips.Count -ne 1) { throw 'Need exactly one active Private Wi-Fi IPv4. Check classroom adapter and profile. See LAN.md.' }
    return $ips[0]
}
if ($MyInvocation.InvocationName -eq '.') { return }
$ip = Select-ClassWifi (Get-NetAdapter -Physical) (Get-NetConnectionProfile) (Get-NetIPAddress -AddressFamily IPv4)
& (Join-Path $PSScriptRoot 'P09-Cast.exe') -desktop (Join-Path $PSScriptRoot 'settings.json') -wifi $ip -open
exit $LASTEXITCODE
