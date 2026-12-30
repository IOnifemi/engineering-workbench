<img src="assets/icon.svg" width="64" height="64" alt="">

# windows_app_

Created in [T3 Code](https://t3.codes).

## Windows system monitor

Milestone 1 provides a read-only snapshot in Windows PowerShell 5.1. The desktop window is planned. See [the delivery plan](PLAN.md) for tests and release criteria.

From the project directory in PowerShell, run

    powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -Command ". .\SystemSnapshot.ps1; Get-SystemSnapshot"

DiskFreeGB reports binary gigabytes (GiB). The execution policy setting applies only to the child process.
