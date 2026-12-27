$winMetadata = Join-Path $env:windir 'System32\WinMetadata'
$ocrReferences = @('/r:System.Runtime.dll','/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll')
foreach ($component in @('Foundation','Media','Graphics','Globalization','Storage')) {
    $ocrReferences += "/r:$winMetadata\Windows.$component.winmd"
}
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
$decoder = Join-Path $packages 'zxing.net\0.16.11\lib\net48\zxing.dll'
if (-not (Test-Path -LiteralPath $decoder)) {
    dotnet restore (Join-Path $PSScriptRoot 'QuickShot.csproj') -p:UseInstalledFramework=true
    if ($LASTEXITCODE -ne 0) { throw 'ZXing.Net restore failed' }
}
$ocrReferences += @("/r:$decoder", "/resource:$decoder,QuickShot.zxing.dll")
