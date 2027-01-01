# Fetches the official CPython embeddable package and NumPy into runtime\python for bundling with Workbench.
# Needed once on a development machine. Versions and SHA-256 values are pinned; a mismatch stops the script.
$ErrorActionPreference='Stop'
[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
$ProgressPreference='SilentlyContinue'
$root=Split-Path -Parent $MyInvocation.MyCommand.Path
$target=Join-Path $root 'runtime\python'
$files=@(
    @{Url='https://www.python.org/ftp/python/3.14.11/python-3.14.11-embed-amd64.zip';Hash='52b9775fe08eb7344068fb2ea161482cd78fdccbbe921603271cd60aaaec5964';Into='.'},
    @{Url='https://files.pythonhosted.org/packages/48/1d/aeee1f52708337ff427aefb5b69e9eb32f78c03cae4bfdaa6c3740fe0d0a/numpy-2.6.0-cp314-cp314-win_amd64.whl';Hash='5b527e3b2b601d6c9cd38ff18bdc06c8a78f22d79f2c691044d0e21302c57774';Into='Lib\site-packages'}
)
if(Test-Path $target){throw "$target already exists. Remove it first to fetch a clean copy."}
$work=Join-Path ([IO.Path]::GetTempPath()) ('workbench-python-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
try{
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $stage=Join-Path $work 'python'
    foreach($f in $files){
        $zip=Join-Path $work ([IO.Path]::GetFileName($f.Url))
        Invoke-WebRequest -UseBasicParsing -Uri $f.Url -OutFile $zip
        if((Get-FileHash $zip -Algorithm SHA256).Hash -ne $f.Hash){throw "Checksum mismatch for $($f.Url)"}
        [IO.Compression.ZipFile]::ExtractToDirectory($zip,(Join-Path $stage $f.Into))
    }
    $signature=Get-AuthenticodeSignature (Join-Path $stage 'python.exe')
    if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Python Software Foundation'){throw 'python.exe is not signed by the Python Software Foundation.'}
    # Isolated module search path: bundled library and packages only.
    $pth=Get-ChildItem $stage -Filter 'python*._pth' | Select-Object -First 1
    [IO.File]::WriteAllLines($pth.FullName,@(($pth.BaseName+'.zip'),'.','Lib\site-packages'))
    # Test suites are not needed at run time.
    Get-ChildItem (Join-Path $stage 'Lib\site-packages') -Recurse -Directory -Filter tests | Sort-Object {$_.FullName.Length} -Descending | ForEach-Object {Remove-Item -LiteralPath $_.FullName -Recurse -Force}
    New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
    Move-Item $stage $target
    Write-Output "Python runtime ready in $target"
}finally{Remove-Item -LiteralPath $work -Recurse -Force}
