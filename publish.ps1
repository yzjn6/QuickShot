[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version='0.1.0',
    [switch]$SkipTests
)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    function Assert-QuickShotExit([string]$Step) {
        if ($LASTEXITCODE -ne 0) { throw "$Step failed with exit code $LASTEXITCODE" }
    }
    if (![Environment]::Is64BitOperatingSystem) { throw 'Windows x64 required' }
    $out=Join-Path $PSScriptRoot "release/$Version"
    $temp=Join-Path $PSScriptRoot ("_local_/publish-"+[guid]::NewGuid().ToString('N'))
    $stage=Join-Path $temp 'app'
    $source=Join-Path $temp 'source'
    $tool=Join-Path $PSScriptRoot '_local_/wix-4.0.6'
    $wix=Join-Path $tool 'wix.exe'
    New-Item -ItemType Directory -Force -Path $stage,$out,$source | Out-Null
    if (!(Test-Path -LiteralPath $wix)) {
        dotnet tool install wix --tool-path $tool --version 4.0.6
        Assert-QuickShotExit 'WiX installation'
    }
    if ((& $wix --version) -notmatch '^4\.0\.6(\+|$)') { throw 'Unexpected WiX version' }
    dotnet restore --locked-mode -p:UseInstalledFramework=true
    Assert-QuickShotExit 'Locked restore'
    if (!$SkipTests) {
        if (!$env:QUICKSHOT_FFMPEG) { & ./install-recording.ps1 | Out-Host }
        & ./tests/run-all.ps1
        Assert-QuickShotExit 'Regression'
    }
    dotnet publish QuickShot.csproj --no-restore -c Release -p:UseInstalledFramework=true "-p:Version=$Version" -o "$temp/bin"
    Assert-QuickShotExit 'Publish'
    foreach($name in 'QuickShot.exe','QuickShot.exe.config'){
        Copy-Item -LiteralPath (Join-Path "$temp/bin" $name) -Destination $stage
    }
    $docs='README.md','CHANGELOG.md','TEST-REPORT.md','KNOWN-LIMITATIONS.md','DEPENDENCIES.md','LICENSE','COPYING','install-recording.ps1','install-formula.ps1','install-ocr.ps1'
    Copy-Item -LiteralPath $docs -Destination $stage
    New-Item -ItemType Directory -Path "$stage/tools" | Out-Null
    Copy-Item -LiteralPath tools/formula.py,tools/formula-requirements.txt,tools/text-ocr.py,tools/ocr-requirements.txt -Destination "$stage/tools"
    Copy-Item -LiteralPath third-party -Destination $stage -Recurse
    $prefix="QuickShot-$Version"
    $msi="$prefix-x64.msi"
    $portable="$prefix-portable-x64.zip"
    $src="$prefix-source.zip"
    & $wix build packaging/QuickShot.wxs -arch x64 -d "Stage=$stage" -d "Version=$Version" -intermediateFolder "$temp/obj" -pdbtype none -o "$temp/$msi"
    Assert-QuickShotExit 'MSI build'
    Set-Content -LiteralPath "$stage/QuickShot.portable" -Value 'Data' -Encoding ascii
    & "$stage/QuickShot.exe" --selftest | Out-Host
    Assert-QuickShotExit 'Portable self-test'
    if(Test-Path -LiteralPath "$stage/Data"){throw 'Unexpected user data in staged package'}
    if(Test-Path -LiteralPath '.git'){
        $files=git -c core.quotepath=false ls-files
        Assert-QuickShotExit 'Source inventory'
    } else {
        $files=Get-Content -LiteralPath 'source-files.txt' -Encoding utf8
    }
    foreach($path in $files) {
        if($path -match '(^|/)\.\.(/|$)|^[/\\]|:|\\|\.(zip|exe|msi|pdb)$'){throw "Invalid source entry $path"}
        $target=Join-Path $source $path
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
        Copy-Item -LiteralPath $path -Destination $target
    }
    Set-Content -LiteralPath "$source/source-files.txt" -Value $files -Encoding utf8
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($source,"$temp/$src")
    [IO.Compression.ZipFile]::CreateFromDirectory($stage,"$temp/$portable")
    $checksums=foreach($name in $msi,$portable,$src) {
        Copy-Item -LiteralPath "$temp/$name" -Destination "$out/$name" -Force
        "$((Get-FileHash -LiteralPath "$out/$name" -Algorithm SHA256).Hash)  $name"
    }
    Set-Content -LiteralPath "$out/SHA256SUMS.txt" -Value $checksums -Encoding ascii
    $checksums
} finally {
    Pop-Location
}
