@echo off
rem Forward the headset's localhost:8080 to this PC's backend over USB.
rem Needed when the Wi-Fi network isolates clients (e.g. campus Wi-Fi), so the
rem headset cannot reach the PC's LAN IP directly.
set ADB=E:\unity\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe
if not exist "%ADB%" set ADB=adb
"%ADB%" reverse tcp:8080 tcp:8080
"%ADB%" reverse --list
echo.
echo Done. Launch ZombieForestVR on the headset (keep the USB cable connected).
pause
