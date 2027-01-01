# Run in a clean checkout after package.cmd. Only the two expected archives are inspected.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$inventory = Get-Content -LiteralPath "$PSScriptRoot\python\runtime.sha256"
$version = (Get-Item "$PSScriptRoot\bin\Workbench.exe").VersionInfo.ProductVersion
$work = Join-Path ([IO.Path]::GetTempPath()) ('ewb-qa-' + [guid]::NewGuid().ToString('N').Substring(0,12))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    foreach ($name in 'EngineeringWorkbench','EngineeringWorkbench-Setup') {
        $zip = "$PSScriptRoot\bin\$name.zip"
        if ((Get-Content -LiteralPath "$zip.sha256") -cne "$((Get-FileHash -LiteralPath $zip).Hash)  $name.zip") {
            throw "Checksum mismatch for $name"
        }
        $dest = Join-Path $work $name
        [IO.Compression.ZipFile]::ExtractToDirectory($zip,$dest)
        $manifest = Get-Content "$dest\release-manifest.json" -Raw | ConvertFrom-Json
        $expected = @('Workbench.exe')
        if ($name -eq 'EngineeringWorkbench-Setup') { $expected += 'Setup.exe' }
        if ($manifest.package -ne $name -or $manifest.executables.Count -ne $expected.Count) {
            throw "Wrong manifest for $name"
        }
        foreach ($exe in $expected) {
            $entry = @($manifest.executables | Where-Object file -eq $exe)
            $hash = (Get-FileHash "$dest\$exe").Hash
            if ($entry.Count -ne 1 -or $entry[0].version -ne $version -or $entry[0].sha256 -ne $hash -or
                $hash -ne (Get-FileHash "$PSScriptRoot\bin\$exe").Hash) { throw "Binary mismatch for $exe" }
        }
        if (Compare-Object $inventory (Get-Content "$dest\runtime.sha256")) { throw 'Runtime inventory changed' }
        if ((Get-ChildItem "$dest\python" -Recurse -File -Force).Count -ne $inventory.Count) { throw 'Unexpected runtime file count' }
        foreach ($line in $inventory) {
            $digest,$path = $line.Split('|')
            if ((Get-FileHash -LiteralPath "$dest\$path").Hash -ne $digest) { throw "Runtime mismatch for $path" }
        }
        & "$dest\python\python.exe" -I -B -c "import numpy as np; assert np.arange(4).sum() == 6"
        if ($LASTEXITCODE -ne 0) { throw "Python smoke test failed for $name" }
        Write-Output "Verified $name $version"
    }
} finally {
    if ((Resolve-Path -LiteralPath $work).Path -eq $work -and (Split-Path $work -Leaf) -match '^ewb-qa-[a-f0-9]{12}$') {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
