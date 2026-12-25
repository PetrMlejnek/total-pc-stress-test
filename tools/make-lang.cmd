@echo off
rem Lists every text of the program for translators (lang\TotalPcStressTest.pot) and checks the translations in the lang folder.
rem Run it after build.cmd whenever texts in the source have changed.
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
set TOOL=%TEMP%\TotalPcStressTest-LangTool.exe
"%CSC%" /nologo /codepage:65001 /target:exe /warn:3 /out:"%TOOL%" /r:System.dll "%~dp0LangTool.cs" "%~dp0..\src\Lang.cs"
if errorlevel 1 exit /b 1
if not exist "%~dp0..\TotalPcStressTest.exe" (
  echo Run build.cmd first: TotalPcStressTest.exe was not found.
  exit /b 1
)
"%TOOL%" extract "%~dp0..\TotalPcStressTest.exe" "%~dp0..\lang\TotalPcStressTest.pot" --wrapper=Report.Lbl --wrapper=L.Few %*
if errorlevel 1 exit /b 1
if exist "%~dp0..\lang\*.po" "%TOOL%" check "%~dp0..\lang\TotalPcStressTest.pot" "%~dp0..\lang\*.po"
