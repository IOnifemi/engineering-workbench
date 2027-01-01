@echo off
setlocal
cd /d "%~dp0"
call "%~dp0build.cmd"
if not "%errorlevel%"=="0" exit /b 1
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:bin\Checks.exe /r:bin\Workbench.exe tests\Checks.cs tests\MotorChecks.cs tests\AcquisitionChecks.cs tests\ReviewChecks.cs tests\MappingChecks.cs tests\RecoveryChecks.cs tests\WorkspaceChecks.cs tests\ExecutionChecks.cs tests\LoopChecks.cs tests\MonitorChecks.cs tests\ShellChecks.cs tests\PythonChecks.cs /r:System.Web.Extensions.dll
if not "%errorlevel%"=="0" exit /b 1
bin\Checks.exe
if not "%errorlevel%"=="0" exit /b 1
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:bin\InstallationChecks.exe /r:bin\Setup.exe tests\InstallationChecks.cs
if not "%errorlevel%"=="0" exit /b 1
bin\InstallationChecks.exe
if not "%errorlevel%"=="0" exit /b 1
