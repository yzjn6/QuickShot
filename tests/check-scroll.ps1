Set-Location (Join-Path $PSScriptRoot "..")
. ./windows-references.ps1
New-Item -ItemType Directory -Force _local_ | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /define:SCROLL_FIXTURE $ocrReferences /target:exe /out:_local_\ScrollTest.exe /main:QuickShot.ScrollTest /recurse:src\*.cs tests\ScrollTest.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
if ($LASTEXITCODE) { throw "Compilation failed" }
& ./_local_/ScrollTest.exe
if ($LASTEXITCODE) { throw "Scroll regression" }
python tests/check-scroll.py
if ($LASTEXITCODE) { throw "Streaming PNG regression" }
