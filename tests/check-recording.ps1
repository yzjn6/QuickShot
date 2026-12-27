Set-Location (Join-Path $PSScriptRoot "..")
. ./windows-references.ps1
New-Item -ItemType Directory -Force _local_ | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo $ocrReferences /target:exe /out:_local_\RecordingTest.exe /main:QuickShot.RecordingTest /recurse:src\*.cs tests\RecordingTest.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
if ($LASTEXITCODE) { throw "Compilation failed" }
if (!$env:QUICKSHOT_FFMPEG) { $tool = (Get-ChildItem _local_/media/imageio_ffmpeg/binaries/ffmpeg*.exe | Select-Object -First 1).FullName }
else { $tool=$env:QUICKSHOT_FFMPEG }
if (!$tool) { throw "Set QUICKSHOT_FFMPEG to the full path of ffmpeg.exe" }
python tests/check-recording.py $tool ./_local_/RecordingTest.exe
if ($LASTEXITCODE) { throw "Media regression" }


