@echo off
setlocal
cd /d "%~dp0"
chcp 65001 >nul
set "ADB=adb"
if exist "%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe" set "ADB=%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe"
"%ADB%" reverse --no-rebind tcp:8787 tcp:8787
if errorlevel 1 goto failed
python -X utf8 bridge.py %1
"%ADB%" reverse --remove tcp:8787
pause
exit /b
:failed
echo Check USB debugging, adb and port 8787.
pause
