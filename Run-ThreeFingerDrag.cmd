@echo off
setlocal
cd /d "%~dp0"
if not exist "dist\ThreeFingerDrag.exe" (
  call "%~dp0Build-EXE.cmd"
  if errorlevel 1 exit /b 1
)
start "" "%~dp0dist\ThreeFingerDrag.exe"
