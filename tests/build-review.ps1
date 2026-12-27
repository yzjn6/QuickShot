Set-Location (Join-Path $PSScriptRoot "..")
New-Item -ItemType Directory -Force _local_ | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /define:REVIEW_THEME /target:winexe /out:_local_\Review.exe /main:QuickShot.Review /recurse:src\*.cs tests\Review.cs tests\Measure.cs tests\Modes.cs tests\Picker.cs tests\IconReview.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
