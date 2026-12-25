@echo off
rem Builds Total PC Stress Test with the C# compiler that ships with Windows (.NET Framework 4.x).
setlocal enabledelayedexpansion
rem The exe is built for any processor: it runs as a 64-bit program on 64-bit Windows and as a 32-bit one on 32-bit Windows.
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo The csc.exe compiler was not found: %CSC%
  exit /b 1
)
rem Translations: every lang\<code>.po file is put inside the exe, so the program stays a single file.
set LANGRES=
for %%F in ("%~dp0lang\*.po") do set LANGRES=!LANGRES! /resource:"%%F",TotalPcStressTest.lang.%%~nxF
"%CSC%" /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ /unsafe /warn:3 ^
  /out:"%~dp0TotalPcStressTest.exe" /win32manifest:"%~dp0app.manifest" /win32icon:"%~dp0app.ico" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll %LANGRES% ^
  "%~dp0src\*.cs"
if errorlevel 1 exit /b 1
echo Done: %~dp0TotalPcStressTest.exe

rem Second build, for Windows 7: it targets .NET Framework 3.5, which Windows 7 has built in, so nothing has to be installed there.
rem It needs the .NET Framework 3.5 files on the build computer (the Windows feature ".NET Framework 3.5"); without them this step is skipped.
set NET2=%WINDIR%\Microsoft.NET\Framework\v2.0.50727
set CORE35=%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\v3.5\System.Core.dll
if not exist "%CORE35%" set CORE35=%ProgramFiles%\Reference Assemblies\Microsoft\Framework\v3.5\System.Core.dll
if not exist "%NET2%\mscorlib.dll" goto no35
if not exist "%NET2%\System.Management.dll" goto no35
if not exist "%CORE35%" goto no35
"%CSC%" /nologo /noconfig /nostdlib+ /codepage:65001 /target:winexe /platform:anycpu /optimize+ /unsafe /warn:3 ^
  /out:"%~dp0TotalPcStressTest-Win7.exe" /win32manifest:"%~dp0app.manifest" /win32icon:"%~dp0app.ico" ^
  /r:"%NET2%\mscorlib.dll" /r:"%NET2%\System.dll" /r:"%NET2%\System.Drawing.dll" /r:"%NET2%\System.Windows.Forms.dll" ^
  /r:"%NET2%\System.Management.dll" /r:"%CORE35%" %LANGRES% ^
  "%~dp0src\*.cs"
if errorlevel 1 exit /b 1
echo Done: %~dp0TotalPcStressTest-Win7.exe
goto :eof
:no35
rem An older TotalPcStressTest-Win7.exe would no longer match the sources and the other file, so it is removed.
if exist "%~dp0TotalPcStressTest-Win7.exe" del "%~dp0TotalPcStressTest-Win7.exe"
echo Skipped TotalPcStressTest-Win7.exe: the .NET Framework 3.5 files were not found on this computer.
