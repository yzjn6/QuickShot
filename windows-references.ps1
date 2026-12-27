$winMetadata = Join-Path $env:windir 'System32\WinMetadata'
$ocrReferences = @('/r:System.Runtime.dll','/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll')
foreach ($component in @('Foundation','Media','Graphics','Globalization','Storage')) {
    $ocrReferences += "/r:$winMetadata\Windows.$component.winmd"
}
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
$decoder = Join-Path $packages 'zxing.net\0.16.11\lib\net48\zxing.dll'
$core = Join-Path $packages "naudio.core\2.2.1\lib\netstandard2.0\NAudio.Core.dll"
$wasapi = Join-Path $packages "naudio.wasapi\2.2.1\lib\netstandard2.0\NAudio.Wasapi.dll"
if (!(Test-Path -LiteralPath $decoder) -or !(Test-Path -LiteralPath $core) -or !(Test-Path -LiteralPath $wasapi)) {
    dotnet restore (Join-Path $PSScriptRoot 'QuickShot.csproj') -p:UseInstalledFramework=true
    if ($LASTEXITCODE -ne 0) { throw 'Dependency restore failed' }
}
$ocrReferences += @("/r:$decoder", "/resource:$decoder,QuickShot.zxing.dll")

$ocrReferences += @("/r:netstandard.dll", "/r:$core", "/r:$wasapi", "/resource:$core,QuickShot.NAudio.Core.dll", "/resource:$wasapi,QuickShot.NAudio.Wasapi.dll")
$wpf = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\WPF'
foreach ($assembly in @('WindowsBase','UIAutomationClient','UIAutomationTypes')) {
    $ocrReferences += "/r:$wpf\$assembly.dll"
}
