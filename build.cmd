@echo off
rem Builds Total PC Stress Test with the C# compiler that ships with Windows (.NET Framework 4.x).
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo The csc.exe compiler was not found: %CSC%
  exit /b 1
)
"%CSC%" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /unsafe /warn:3 ^
  /out:"%~dp0TotalPcStressTest.exe" /win32manifest:"%~dp0app.manifest" /win32icon:"%~dp0app.ico" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll ^
  "%~dp0src\*.cs"
if errorlevel 1 exit /b 1
echo Done: %~dp0TotalPcStressTest.exe
