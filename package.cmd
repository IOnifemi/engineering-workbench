@echo off
setlocal
cd /d "%~dp0"
call "%~dp0test.cmd"
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0PackageRelease.ps1"
