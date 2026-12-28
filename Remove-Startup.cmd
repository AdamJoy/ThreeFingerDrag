@echo off
echo Remove only the ThreeFingerDrag entry from your Windows sign-in startup?
choice /C YN /N /M "Y = remove, N = cancel: "
if not errorlevel 1 exit /b 0
if errorlevel 2 exit /b 0
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v ThreeFingerDrag /f
echo If the entry was not found, it was already removed.
pause
