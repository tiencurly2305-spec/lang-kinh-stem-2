@echo off
setlocal
cd /d "%~dp0" || exit /b 1
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -File "%~dp0windows\Start-LAN.ps1"
if errorlevel 1 (
 echo Stop. Verify Private Wi-Fi, TLS, ports and local policy. Read LAN.md.
 pause
 exit /b 1
)
