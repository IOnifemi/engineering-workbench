param([switch]$RequireSigned,[string]$PublisherThumbprint)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$allowed = @{
    'System.Windows.Forms'='b77a5c561934e089'; 'mscorlib'='b77a5c561934e089'
    'System'='b77a5c561934e089'; 'System.Core'='b77a5c561934e089'
    'System.Drawing'='b03f5f7f11d50a3a'; 'System.Web.Extensions'='31bf3856ad364e35'
}
$inventory = foreach ($exe in 'Workbench.exe','Setup.exe') {
    $path=(Resolve-Path "bin\$exe").Path
    $bytes=[IO.File]::ReadAllBytes($path)
    $assembly=[Reflection.Assembly]::ReflectionOnlyLoad($bytes)
    $references=foreach($r in $assembly.GetReferencedAssemblies()){
        $token=[BitConverter]::ToString($r.GetPublicKeyToken()).Replace('-','')
        if (!$allowed.ContainsKey($r.Name) -or $token -ne $allowed[$r.Name] -or $r.Version.ToString() -ne '4.0.0.0'){
            throw "Unexpected assembly reference $r"
        }
        $r.FullName
    }
    $signature=Get-AuthenticodeSignature -LiteralPath $path
    if($RequireSigned -and (!$PublisherThumbprint -or $signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $PublisherThumbprint -or !$signature.TimeStamperCertificate)){
        throw "$exe requires a valid timestamped signature from the expected publisher."
    }
    if($signature.Status -notin 'Valid','NotSigned'){throw "Invalid signature on $exe"}
    [pscustomobject]@{file=$exe;version=(Get-Item $path).VersionInfo.ProductVersion;sha256=(Get-FileHash $path).Hash;signature=$signature.Status.ToString();references=@($references)}
}
if(!$inventory[0].version -or $inventory[0].version -ne $inventory[1].version){throw 'Build versions do not match.'}
$files = @("bin/Workbench.exe","bin/Sample-appendix.html","bin/Sample-summary.html","bin/Sample-reduced.html","README.md")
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
if(!(Test-Path "runtime\python")){throw "Run GetPython.ps1 before release packaging."}
foreach($line in Get-Content python/runtime.sha256){
    $hash,$relative=$line.Split('|')
    $to=Join-Path $stage $relative
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to)) | Out-Null
    Copy-Item -LiteralPath "bin\$relative" -Destination $to
    if((Get-FileHash -LiteralPath $to).Hash -ne $hash){throw "Runtime mismatch for $relative"}
}
Copy-Item python/runtime.sha256,THIRD-PARTY.md -Destination $stage
function Write-Package([string]$name) {
    $entries=@($inventory | Where-Object {Test-Path -LiteralPath (Join-Path $stage $_.file)})
    foreach($entry in $entries){
        if((Get-FileHash (Join-Path $stage $entry.file)).Hash -ne $entry.sha256){throw 'Staged binary changed.'}
    }
    [pscustomobject]@{package=$name;executables=$entries;runtime='Windows .NET Framework 4.x';scope='Direct managed references. Python runtime hashes in runtime.sha256.'} |
        ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 -LiteralPath "$stage\release-manifest.json"
    $zip = Join-Path $PSScriptRoot "bin\$name.zip"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $tempZip="$zip.$([guid]::NewGuid()).tmp"
    [IO.Compression.ZipFile]::CreateFromDirectory($stage,$tempZip,[IO.Compression.CompressionLevel]::Optimal,$false)
    if(Test-Path -LiteralPath $zip){[IO.File]::Replace($tempZip,$zip,"$tempZip.bak");Remove-Item -LiteralPath "$tempZip.bak"}
    else{[IO.File]::Move($tempZip,$zip)}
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
