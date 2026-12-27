Set-Location (Join-Path $PSScriptRoot "..")
. ./windows-references.ps1
New-Item -ItemType Directory -Force _local_ | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo $ocrReferences /target:exe /out:_local_\TranslationTest.exe /main:QuickShot.TranslationTest /recurse:src\*.cs tests\TranslationTest.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
if ($LASTEXITCODE) { throw "Compilation failed" }
python tests/check-translation.py ./_local_/TranslationTest.exe
if ($LASTEXITCODE) { throw "Translation regression" }
