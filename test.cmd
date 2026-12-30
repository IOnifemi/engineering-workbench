@echo off
setlocal
cd /d "%~dp0"
call "%~dp0build.cmd"
if errorlevel 1 exit /b 1
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:bin\Checks.exe /r:bin\Workbench.exe tests\Checks.cs
if errorlevel 1 exit /b 1
bin\Checks.exe
