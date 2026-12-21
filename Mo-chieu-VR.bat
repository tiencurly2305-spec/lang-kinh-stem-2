@echo off
setlocal
title Chieu VR len laptop
echo Dang tim dien thoai qua Wi-Fi...
powershell.exe -NoLogo -NoProfile -Command "$wifi = Get-NetIPConfiguration | Where-Object { $_.IPv4DefaultGateway -and ($_.InterfaceAlias -match 'Wi.?Fi|WLAN|Wireless' -or [string]$_.NetAdapter.NdisPhysicalMedium -match '^(1|9)$|802\.11|Wireless') }; foreach ($network in $wifi) { foreach ($gateway in $network.IPv4DefaultGateway) { $url = 'http://' + $gateway.NextHop + ':8765/video'; try { $request = [Net.WebRequest]::Create($url); $request.Proxy = $null; $request.Timeout = 2500; $request.AllowAutoRedirect = $false; $response = $request.GetResponse(); try { $isVideo = $response.ContentType -like 'multipart/x-mixed-replace*' } finally { $response.Close() }; if ($isVideo) { Start-Process $url; exit 0 } } catch { continue } } }; exit 1"
if errorlevel 1 (
    echo Chua nhan duoc hinh.
    echo Ket noi laptop vao Wi-Fi do Honor phat va bat Chieu laptop trong app VR.
    echo Neu dang mo trang chieu o tab khac, hay dong tab do roi thu lai.
    pause
    exit /b 1
)
exit /b 0
