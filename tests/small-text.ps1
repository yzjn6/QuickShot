Set-Location (Join-Path $PSScriptRoot "..")
. ./windows-references.ps1
$exe="SmallText-$PID.exe"
try {
    & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo $ocrReferences /target:exe "/out:$exe" /main:QuickShot.SmallTextTest /recurse:src\*.cs tests\SmallTextTest.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
    if ($LASTEXITCODE) { throw 'Compilation failed' }
    & ".\$exe"
    if ($LASTEXITCODE) { throw 'Small text OCR regression. Run install-ocr.ps1 first.' }
} finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}
