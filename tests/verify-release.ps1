param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version='0.1.0')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$release=Join-Path $root "release/$Version"
$stage=Join-Path $root ("_local_/verify-"+[guid]::NewGuid().ToString('N'))
$prefix="QuickShot-$Version"
$expected=@("$prefix-x64.msi","$prefix-portable-x64.zip","$prefix-source.zip")
$entries=Get-Content -LiteralPath "$release/SHA256SUMS.txt"
if($entries.Count -ne 3){throw 'Expected three package hashes'}
foreach($name in $expected){
    $hash=(Get-FileHash -LiteralPath "$release/$name" -Algorithm SHA256).Hash
    if("$hash  $name" -notin $entries){throw "Checksum mismatch $name"}
}
New-Item -ItemType Directory -Path $stage -Force | Out-Null
$msi=Join-Path $release $expected[0]
$target=Join-Path $stage 'admin'
$process=Start-Process -FilePath msiexec.exe -ArgumentList "/a `"$msi`" /qn TARGETDIR=`"$target`" /L*v `"$stage/admin.log`"" -WindowStyle Hidden -Wait -PassThru
if($process.ExitCode){throw "Administrative extraction failed $($process.ExitCode)"}
Expand-Archive -LiteralPath "$release/$($expected[1])" -DestinationPath "$stage/portable"
Expand-Archive -LiteralPath "$release/$($expected[2])" -DestinationPath "$stage/source"
$installed=@(Get-ChildItem -LiteralPath $target -Filter QuickShot.exe -Recurse -File)
if($installed.Count -ne 1){throw 'Unexpected installer layout'}
$directory=$installed[0].DirectoryName
if(Test-Path -LiteralPath "$directory/QuickShot.portable"){throw 'Installer includes portable marker'}
if(!(Test-Path -LiteralPath "$stage/portable/QuickShot.portable")){throw 'Missing portable marker'}
foreach($file in 'QuickShot.exe','QuickShot.exe.config','README.md','LICENSE','COPYING','CHANGELOG.md','TEST-REPORT.md','DEPENDENCIES.md','KNOWN-LIMITATIONS.md','install-recording.ps1','install-formula.ps1','install-ocr.ps1','tools/text-ocr.py','tools/ocr-requirements.txt','tools/formula.py','tools/formula-requirements.txt','third-party/Apache-2.0.txt','third-party/NAudio-MIT.txt'){
    if((Get-FileHash -LiteralPath "$directory/$file").Hash -ne (Get-FileHash -LiteralPath "$stage/portable/$file").Hash){
        throw "Package file mismatch $file"
    }
}
foreach($base in $directory,"$stage/portable"){
    $exe=Join-Path $base 'QuickShot.exe'
    $bytes=[IO.File]::ReadAllBytes($exe)
    $pe=[BitConverter]::ToInt32($bytes,60)
    if([BitConverter]::ToUInt16($bytes,$pe+4) -ne 0x8664){throw 'Not AMD64'}
    if([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion -ne "$Version.0"){throw 'Incorrect application version'}
    if(!( [Text.Encoding]::UTF8.GetString($bytes).Contains('PerMonitorV2') )){throw 'Missing DPI manifest'}
    if((Test-Path -LiteralPath "$base/tools/formula") -or (Test-Path -LiteralPath "$base/Data") -or (Test-Path -LiteralPath "$base/tools/ffmpeg.exe")){throw 'Unexpected runtime files'}
    & $exe --selftest | Out-Host
    if($LASTEXITCODE){throw "Self-test failed $exe"}
}
$inventory=Get-Content "$stage/source/source-files.txt" -Encoding utf8
foreach($file in 'QuickShot.csproj','global.json','packages.lock.json','build.ps1','publish.ps1','packaging/QuickShot.wxs','Res/logo.ico','tests/run-all.ps1','src/Program.cs'){
    if($file -notin $inventory){throw "Missing source entry $file"}
}
if(Get-ChildItem -LiteralPath "$stage/source" -Recurse -File | Where-Object Extension -In '.exe','.msi','.zip','.pdb'){
    throw 'Unexpected binary in source package'
}
Write-Output "Hashes, MSI extraction, portable isolation, executable version, AMD64, manifest, self-tests and source inventory verified"
Write-Output $stage
