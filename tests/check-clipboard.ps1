Set-Location (Join-Path $PSScriptRoot "..")
. ./windows-references.ps1
New-Item -ItemType Directory -Force _local_ | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo $ocrReferences /target:exe /out:_local_\ClipboardTest.exe /main:QuickShot.CaptureForm /recurse:src\*.cs tests\ClipboardTest.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
if ($LASTEXITCODE) { throw "Compilation failed" }
& ./_local_/ClipboardTest.exe
if ($LASTEXITCODE) { throw "Clipboard regression" }
