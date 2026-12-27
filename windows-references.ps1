$winMetadata = Join-Path $env:windir 'System32\WinMetadata'
$ocrReferences = @('/r:System.Runtime.dll','/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll')
foreach ($component in @('Foundation','Media','Graphics','Globalization','Storage')) {
    $ocrReferences += "/r:$winMetadata\Windows.$component.winmd"
}
