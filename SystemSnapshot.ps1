# Read-only system metrics. Dot-sourcing this file only defines functions.

function Get-SystemSnapshot {
    [CmdletBinding()]
    param()

    $cpu = Get-CimInstance -ClassName Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'" -ErrorAction Stop
    $os = Get-CimInstance -ClassName Win32_OperatingSystem -ErrorAction Stop
    $disk = Get-CimInstance -ClassName Win32_LogicalDisk -Filter "DeviceID='$env:SystemDrive'" -ErrorAction Stop

    # A missing value would otherwise be cast to a misleading 0.
    if ($null -eq $cpu.PercentProcessorTime) { throw 'CPU load is unavailable.' }
    if (-not $os.TotalVisibleMemorySize -or $null -eq $os.FreePhysicalMemory) { throw 'Memory information is unavailable.' }
    if ($null -eq $disk.FreeSpace) { throw "Free space for drive $env:SystemDrive is unavailable." }

    if ($cpu.PercentProcessorTime -lt 0 -or $cpu.PercentProcessorTime -gt 100) { throw 'CPU load is out of range.' }
    if ($os.FreePhysicalMemory -lt 0 -or $os.FreePhysicalMemory -gt $os.TotalVisibleMemorySize) { throw 'Memory reading is out of range.' }

    $usedMemory =[double]$os.TotalVisibleMemorySize - [double]$os.FreePhysicalMemory

    [pscustomobject]@{
        CpuPercent    = [double]$cpu.PercentProcessorTime
        MemoryPercent = [math]::Round(100 * $usedMemory / [double]$os.TotalVisibleMemorySize, 1)
        DiskFreeGB    = [math]::Round([double]$disk.FreeSpace / 1GB, 2)
        Timestamp     = Get-Date
    }
}
