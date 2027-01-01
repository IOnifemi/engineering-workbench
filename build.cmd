@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist bin mkdir bin
"%CSC%" /nologo /optimize+ /target:winexe /win32icon:assets\workbench.ico /out:bin\Workbench.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /resource:assets\mark.png,Mark.png App.cs Engine.cs MotorWindow.cs Identification.cs Acquisition.cs Sources.cs Review.cs Appendix.cs Studio.cs Criteria.cs Mapping.cs Issues.cs Reports.cs RecoveryStore.cs Reliability.cs Version.cs ProjectFile.cs Workspace.cs Registers.cs Execution.cs TestDesk.cs
if errorlevel 1 exit /b 1
"%CSC%" /nologo /optimize+ /target:winexe /win32icon:assets\workbench.ico /out:bin\Setup.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll Setup.cs Version.cs
if errorlevel 1 exit /b 1
if not exist bin\examples mkdir bin\examples
copy /Y examples\*.csv bin\examples\ >nul
