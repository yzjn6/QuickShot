Set-Location (Join-Path $PSScriptRoot "..")
. ./windows-references.ps1
New-Item -ItemType Directory -Force _local_ | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo $ocrReferences /optimize+ /target:exe /out:_local_\SessionStress.exe /main:QuickShot.CaptureForm /recurse:src\*.cs tests\SessionStress.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
if ($LASTEXITCODE) { throw "Compilation failed" }
& ./_local_/SessionStress.exe
if ($LASTEXITCODE) { throw "Session stress regression" }
