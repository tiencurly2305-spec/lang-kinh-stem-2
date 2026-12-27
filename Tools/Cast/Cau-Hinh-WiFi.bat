@echo off
setlocal
cd /d "%~dp0"
if not exist "windows\P09-Cast.exe" goto missing
if not exist "windows\settings.json" goto missing
if "%PROCESSOR_ARCHITECTURE%"=="x86" if not defined PROCESSOR_ARCHITEW6432 goto missing
if not exist "%SystemRoot%\System32\rundll32.exe" goto missing
echo P09 - Wi-Fi noi bo. Mo bang Edge hoac Chrome. Doc LAN.md de ghep kinh.
"windows\P09-Cast.exe" -desktop "windows\settings.json" -setup
if errorlevel 1 echo Kiem tra cong dang dung, dia chi Wi-Fi va han chung chi trong LAN.md.
pause
exit /b
:missing
echo Hay giai nen day du goi Windows x64 va kiem tra windows\settings.json.
pause
exit /b 1
