param([string]$Destination = $PSScriptRoot, [string]$OfflineWheel)
$ErrorActionPreference = 'Stop'
$wheelHash = '02fa47c83703c37df6bfe4896aab339013f62bf02c5ebf2dce6da56af04ffc0a'
$binaryHash = '2ce797a0f88d7f067180338fb227f7b1928ea727bd9a4d7a1d022f7c52af71a3'
$url = 'https://files.pythonhosted.org/packages/2c/c6/fa760e12a2483469e2bf5058c5faff664acf66cadb4df2ad6205b016a73d/imageio_ffmpeg-0.6.0-py3-none-win_amd64.whl'
$Destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$toolsFolder = Join-Path $Destination 'tools'
$target = Join-Path $toolsFolder 'ffmpeg.exe'
if (Test-Path -LiteralPath $target) {
    if ((Get-FileHash -LiteralPath $target).Hash -ne $binaryHash) { throw 'An existing FFmpeg installation was left unchanged.' }
    Write-Output $target
    return
}
New-Item -ItemType Directory -Force -Path $toolsFolder | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$temp = Join-Path $toolsFolder ([guid]::NewGuid().ToString('N')+'.tmp')
$download = $null
try {
    if (!$OfflineWheel) {
        $download = [IO.Path]::GetTempFileName()
        Invoke-WebRequest -Uri $url -OutFile $download -UseBasicParsing
        $OfflineWheel = $download
    }
    if ((Get-FileHash -LiteralPath $OfflineWheel).Hash -ne $wheelHash) { throw 'Package checksum mismatch' }
    $archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $OfflineWheel).Path)
    try {
        $binary = $archive.GetEntry('imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v7.1.exe')
        [IO.Compression.ZipFileExtensions]::ExtractToFile($binary,$temp)
    } finally { $archive.Dispose() }
    if ((Get-FileHash -LiteralPath $temp).Hash -ne $binaryHash) { throw 'Binary checksum mismatch' }
    [IO.File]::Move($temp,$target)
    Write-Output $target
} finally {
    if ($download -and (Test-Path -LiteralPath $download)) { Remove-Item -LiteralPath $download }
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
