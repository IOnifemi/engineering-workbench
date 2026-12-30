# Synthetic test data only. Integrate ideal interval RPM, then quantize cumulative counts.
$ErrorActionPreference = 'Stop'
foreach ($name in 'Estimate','Validate','Mismatch') {
    $inputs = if ($name -eq 'Estimate') { @(0,35,65,20,50,0,-25,0) } else { @(0,20,55,40,0,-15,30,0) }
    $gain = if ($name -eq 'Mismatch') { 4.0 } else { 18.0 }
    $pole = [Math]::Exp(-20.0/180.0)
    $rpm = 0.0
    $count = 0.0
    $rows = @('time_ms,encoder_count,duty_pct')
    for ($i=0; $i -le 320; $i++) {
        $u = $inputs[[Math]::Min(7,[Math]::Floor($i/40.0))]
        $rows += '{0},{1},{2}' -f ($i*20),[long][Math]::Round($count),$u
        $delayed = $inputs[[Math]::Max(0,[Math]::Floor(($i-2)/40.0))]
        $rpm = $pole*$rpm + (1-$pole)*$gain*$delayed
        $count += $rpm*12000.0*20.0/60000.0
    }
    $rows | Set-Content -Encoding ASCII -LiteralPath (Join-Path $PSScriptRoot "../examples/Encoder-$name.csv")
}
