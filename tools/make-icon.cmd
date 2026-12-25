@echo off
rem Makes app.ico, the program's icon, from the drawing in tools\MakeIcon.cs.
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set ROOT=%~dp0..
set OUT=%TEMP%\TotalPcStressTest-MakeIcon.exe
if not exist "%CSC%" (
  echo The csc.exe compiler was not found: %CSC%
  exit /b 1
)
"%CSC%" /nologo /codepage:65001 /target:exe /platform:x64 /optimize+ /warn:3 /out:"%OUT%" ^
  /r:System.dll /r:System.Drawing.dll "%~dp0MakeIcon.cs"
if errorlevel 1 exit /b 1
"%OUT%" "%ROOT%\app.ico" %1
if errorlevel 1 (
  del "%OUT%"
  exit /b 1
)
del "%OUT%"
echo Done: app.ico
