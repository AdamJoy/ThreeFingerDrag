@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Windows .NET Framework C# compiler was not found.
  echo Please use Windows 10/11 with .NET Framework installed.
  pause
  exit /b 1
)
if not exist "dist" mkdir "dist"
if not exist "dist" goto :failed
set "BUILDFILE=dist\ThreeFingerDrag-build-%RANDOM%-%RANDOM%.exe"
echo Building ThreeFinger Drag v0.4.8 ...
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /main:TouchpadMonitor.Program /out:"%BUILDFILE%" /win32icon:"ThreeFingerDrag.ico" /win32manifest:"app.manifest" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll "TouchpadMonitor.cs" "DragController.cs" "AppSettings.cs" "ResumePolicy.cs" "PerformanceProbe.cs" "AssemblyInfo.cs"
if errorlevel 1 goto :failed
echo Running gesture and settings self-tests ...
start "" /wait "%CD%\%BUILDFILE%" --self-test
if errorlevel 1 goto :failed
move /Y "%BUILDFILE%" "dist\ThreeFingerDrag.exe" >nul
if errorlevel 1 (
  echo Cannot replace EXE. Exit ThreeFinger Drag from its tray menu and retry.
  goto :failed
)
echo Build and self-tests passed.
echo EXE: "%CD%\dist\ThreeFingerDrag.exe"
exit /b 0
:failed
if defined BUILDFILE if exist "%BUILDFILE%" del /q "%BUILDFILE%"
echo Build failed. Please send a screenshot of the error.
pause
exit /b 1
