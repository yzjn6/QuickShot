Set-Location (Join-Path $PSScriptRoot "..")
. ./windows-references.ps1
New-Item -ItemType Directory -Force _local_ | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /define:RECORD_FIXTURE $ocrReferences /target:exe /out:_local_\MediaTest.exe /main:QuickShot.MediaTest /recurse:src\*.cs tests\MediaTest.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
if ($LASTEXITCODE) { throw "Compilation failed" }
$tool = if ($env:QUICKSHOT_FFMPEG) { $env:QUICKSHOT_FFMPEG } else { Join-Path (Get-Location) "tools\ffmpeg.exe" }
if (!(Test-Path -LiteralPath $tool)) { throw "Run ./install-recording.ps1 or set QUICKSHOT_FFMPEG to the full path of ffmpeg.exe" }
python tests/check-media.py $tool ./_local_/MediaTest.exe
if ($LASTEXITCODE) { throw "Media regression" }
