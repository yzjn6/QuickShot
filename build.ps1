$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot 'QuickShot.exe'
$src = Join-Path $PSScriptRoot 'src'
$icon = Join-Path $PSScriptRoot 'Res\logo.ico'

if (-not (Test-Path $csc)) {
    Write-Error "未找到 csc.exe：$csc"
    exit 1
}

. (Join-Path $PSScriptRoot "windows-references.ps1")
& $csc /nologo $ocrReferences /optimize+ /platform:x64 /win32manifest:"$PSScriptRoot\app.manifest" /target:winexe /out:$out `
       /recurse:"$src\*.cs" `
       /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll `
       /win32icon:"$icon"

if ($LASTEXITCODE -eq 0) {
    $size = [math]::Round((Get-Item $out).Length / 1KB, 1)
    Write-Host "编译成功：$out （$size KB）"
} else {
    Write-Error "编译失败，退出码 $LASTEXITCODE"
    exit $LASTEXITCODE
}
