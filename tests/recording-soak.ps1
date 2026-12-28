param([ValidateRange(5,3600)][int]$Seconds=600)
$ErrorActionPreference='Stop'
Set-Location (Join-Path $PSScriptRoot '..')
. ./windows-references.ps1
$root=Join-Path $PWD ("_local_/record-soak-"+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$tool=Join-Path $PWD 'tools/ffmpeg.exe'
$exe=Join-Path $root 'RecordingSoak.exe'
Write-Output $root
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /define:RECORD_FIXTURE $ocrReferences /optimize+ /target:exe "/out:$exe" /main:QuickShot.RecordingSession /recurse:src\*.cs tests\RecordingSoak.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
if ($LASTEXITCODE) { throw 'Build failed' }
& $exe $tool $root $Seconds | Tee-Object -FilePath "$root/summary.txt"
if ($LASTEXITCODE) { throw 'Capture failed' }
& $tool -v error -xerror -progress "$root/decode.log" -i "$root/sample.mp4" -map 0:v -f null -
if ($LASTEXITCODE) { throw 'Decode failed' }
$frames=(Select-String -Path "$root/decode.log" -Pattern '^frame=(\d+)' | Select-Object -Last 1).Matches[0].Groups[1].Value
if ([int]$frames -lt $Seconds*30) { throw "Too few frames: $frames" }
Write-Output "Decoded $frames frames"
python tests/recording-metrics.py $root
if ($LASTEXITCODE) { throw 'Frame comparison failed' }
