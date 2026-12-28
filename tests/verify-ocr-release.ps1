param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version='0.1.2')
$ErrorActionPreference='Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $zip='release/QuickShot-OCR.zip'
    $hash=(Get-FileHash $zip).Hash.ToLowerInvariant()
    if ((Get-Content "$zip.sha256") -ne "$hash  QuickShot-OCR.zip") { throw 'Enhanced package checksum mismatch' }
    $dir="_local_/ocr-verify-"+[guid]::NewGuid().ToString('N')
    $portable="release/$Version/QuickShot-$Version-portable-x64.zip"
    $expected=(Get-FileHash $portable).Hash+'  '+(Split-Path -Leaf $portable)
    if ($expected -notin (Get-Content "release/$Version/SHA256SUMS.txt")) { throw 'Portable checksum mismatch' }
    python -m zipfile -e $zip $dir
    if ($LASTEXITCODE) { throw 'Extraction failed' }
    Expand-Archive -LiteralPath $portable -DestinationPath "$dir/base"
    $app="$dir/QuickShot-OCR"
    foreach($name in 'QuickShot.exe','QuickShot.exe.config','tools/text-ocr.py','tools/ocr-requirements.txt','install-formula.ps1','tools/formula.py','tools/formula-requirements.txt','install-recording.ps1') {
        if ((Get-FileHash "$app/$name").Hash -ne (Get-FileHash "$dir/base/$name").Hash) { throw "File differs $name" }
    }
    if ((Get-Item "$app/QuickShot.exe").VersionInfo.FileVersion -ne "$Version.0") { throw 'Version mismatch' }
    if (!(Test-Path "$app/QuickShot.portable") -or (Test-Path "$app/Data")) { throw 'Incorrect portable data layout' }
    & "$app/QuickShot.exe" --selftest | Out-Host
    if ($LASTEXITCODE) { throw 'Self-test failed' }
    . ./windows-references.ps1
    foreach($test in 'SmallTextTest','PageAccuracy') {
        & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo $ocrReferences /target:exe "/out:$app/$test.exe" "/main:QuickShot.$test" /recurse:src\*.cs "tests\$test.cs" /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
        if ($LASTEXITCODE) { throw "Compilation failed $test" }
        & "$app/$test.exe"
        if ($LASTEXITCODE) { throw "Bundled OCR regression $test" }
    }
    Write-Output "QuickShot $Version enhanced package verified $hash"
} finally { Pop-Location }
