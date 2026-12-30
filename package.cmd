@echo off
setlocal
cd /d "%~dp0"
call "%~dp0test.cmd"
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; Compress-Archive -Path bin\Workbench.exe,bin\Sample-appendix.html,bin\Sample-summary.html,examples,README.md,PLAN.md,LAB.md,docs -DestinationPath bin\EngineeringWorkbench.zip -Force; Get-FileHash bin\EngineeringWorkbench.zip | Format-List"
