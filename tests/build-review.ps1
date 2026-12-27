Set-Location (Join-Path $PSScriptRoot "..")
. ./windows-references.ps1
New-Item -ItemType Directory -Force _local_ | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo $ocrReferences /define:REVIEW_THEME /target:winexe /out:_local_\Review.exe /main:QuickShot.Review /recurse:src\*.cs tests\Review.cs tests\Measure.cs tests\Modes.cs tests\Picker.cs tests\IconReview.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
