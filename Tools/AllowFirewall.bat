@echo off
setlocal

net session >nul 2>&1
if not "%errorlevel%"=="0" (
    echo Requesting administrator rights...
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)

echo Adding Windows Firewall rules for Arrtifact (UDP/TCP 7777, all profiles)...
netsh advfirewall firewall delete rule name="Arrtifact UDP 7777" >nul 2>&1
netsh advfirewall firewall delete rule name="Arrtifact TCP 7777" >nul 2>&1
netsh advfirewall firewall add rule name="Arrtifact UDP 7777" dir=in action=allow protocol=UDP localport=7777 profile=any
netsh advfirewall firewall add rule name="Arrtifact TCP 7777" dir=in action=allow protocol=TCP localport=7777 profile=any

echo.
echo Done. Run this on the HOST PC (the one that starts Host/Server).
echo If the game uses another port, change 7777 in this file.
pause
