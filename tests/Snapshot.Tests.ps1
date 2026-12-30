# No-dependency checks. Run: powershell -NoProfile -File tests\Snapshot.Tests.ps1
$ErrorActionPreference = 'Stop'
$script:failures = 0

function Assert-True([bool]$Condition, [string]$Name) {
    if ($Condition) { Write-Host "PASS  $Name" }
    else { Write-Host "FAIL  $Name"; $script:failures++ }
}

$source = Join-Path $PSScriptRoot '..\SystemSnapshot.ps1'

$output = @(. $source)
Assert-True ($output.Count -eq 0) 'Dot-sourcing produces no output'
Assert-True ($null -ne (Get-Command Get-SystemSnapshot -CommandType Function -ErrorAction SilentlyContinue)) 'Get-SystemSnapshot is defined'

$before = Get-Date
$result = @(Get-SystemSnapshot)
$after = Get-Date
Assert-True ($result.Count -eq 1) 'Returns exactly one object'
$snapshot = $result[0]

foreach ($name in 'CpuPercent', 'MemoryPercent', 'DiskFreeGB') {
    Assert-True ($snapshot.$name -is [double]) "$name is numeric"
}
Assert-True ($snapshot.CpuPercent -ge 0 -and $snapshot.CpuPercent -le 100) 'CpuPercent is 0-100'
Assert-True ($snapshot.MemoryPercent -gt 0 -and $snapshot.MemoryPercent -le 100) 'MemoryPercent is in (0, 100]'
Assert-True ($snapshot.DiskFreeGB -ge 0) 'DiskFreeGB is not negative'

$drive = New-Object System.IO.DriveInfo $env:SystemDrive
Assert-True ([math]::Abs($snapshot.DiskFreeGB - $drive.TotalFreeSpace / 1GB) -lt 1) 'DiskFreeGB matches the system drive (within 1 GB)'
Assert-True ($snapshot.Timestamp -is [datetime]) 'Timestamp is a DateTime'
Assert-True ($snapshot.Timestamp -ge $before -and $snapshot.Timestamp -le $after) 'Timestamp is from this call'

# Simulate a failing CIM query; the function must throw rather than return zeros.
function Get-CimInstance { [CmdletBinding()] param($ClassName, $Filter) }
$threw = $false
try { Get-SystemSnapshot | Out-Null } catch { $threw = $true }
Assert-True $threw 'Throws when metrics are unavailable'

# Simulate readings, first valid and then out of range.
function Get-CimInstance {
    [CmdletBinding()] param($ClassName, $Filter)
    [pscustomobject]@{ PercentProcessorTime = $fakeCpu; TotalVisibleMemorySize = 100; FreePhysicalMemory = $fakeFree; FreeSpace = 1GB }
}
foreach ($case in @(
        @{ Cpu = 50; Free = 25; Throws = $false; Name = 'Accepts valid simulated readings' },
        @{ Cpu = 101; Free = 25; Throws = $true; Name = 'Rejects CPU above 100' },
        @{ Cpu = 50; Free = 101; Throws = $true; Name = 'Rejects free memory above total' })) {
    $fakeCpu = $case.Cpu
    $fakeFree = $case.Free
    $threw = $false
    try { Get-SystemSnapshot | Out-Null } catch { $threw = $true }
    Assert-True ($threw -eq $case.Throws) $case.Name
}
Remove-Item Function:\Get-CimInstance

if ($script:failures) { Write-Host "$($script:failures) check(s) failed."; exit 1 }
Write-Host 'All checks passed.'
exit 0
