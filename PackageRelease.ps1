$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$files = @("bin/Workbench.exe","bin/Sample-appendix.html","bin/Sample-summary.html","README.md")
$names = @("Nominal","Gap","Late","Encoder-Estimate","Encoder-Validate","Encoder-Mismatch","Mapped-drive")
$stage = Join-Path $PSScriptRoot "bin\release"
if (Test-Path -LiteralPath $stage) { $stage = Join-Path $PSScriptRoot ("bin\release-"+[guid]::NewGuid()) }
New-Item -ItemType Directory -Path "$stage\examples" | Out-Null
foreach ($file in $files) {
    $relative = $file -replace '^bin/',''
    Copy-Item -LiteralPath $file -Destination (Join-Path $stage $relative)
}
$guide=Get-Content -LiteralPath "$stage\README.md" -Raw
$guide=$guide.Replace(" See the [product specification](docs/PRODUCT.md).","").Replace("See [delivery plan](PLAN.md) and [lab integration register](LAB.md).","")
Set-Content -LiteralPath "$stage\README.md" -Value $guide -Encoding UTF8
foreach ($name in $names) { Copy-Item -LiteralPath "examples/$name.csv" -Destination "$stage\examples" }
function Write-Package([string]$name) {
    $zip = Join-Path $PSScriptRoot "bin\$name.zip"
    Compress-Archive -Path "$stage\*" -DestinationPath $zip -Force
    $hash=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    "$hash  $name.zip" | Set-Content -Encoding ASCII -LiteralPath "$zip.sha256"
    Write-Output "$name $hash"
}
Write-Package "EngineeringWorkbench"
Copy-Item -LiteralPath "bin/Setup.exe","INSTALL.md" -Destination $stage
Write-Package "EngineeringWorkbench-Setup"
if ((Resolve-Path -LiteralPath $stage).Path -eq $stage -and $stage.StartsWith("$PSScriptRoot\bin\release")) {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
