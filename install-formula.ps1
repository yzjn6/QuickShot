[CmdletBinding()]
param(
    [string]$Destination=$PSScriptRoot,
    [string]$Python='python',
    [string]$OfflineFolder,
    [string]$ModelFolder
)
$ErrorActionPreference='Stop'
$homePath=Join-Path $Destination 'tools/formula'
$models=Join-Path $homePath 'models'
$runtime=Join-Path $homePath 'runtime'
$exe=Join-Path $runtime 'Scripts/python.exe'
$requirements=Join-Path $PSScriptRoot 'tools/formula-requirements.txt'
$hashes=[ordered]@{
    'tokenizer.json'='1DC27B18D6A518D0D5FF3F4BB7BD98521FE80AD39E5B2A246D4109F1BB9D5019'
    'image_resizer.onnx'='E0B075C39700F64D50400F39C8FC186BBB3B5D84D31864008313F376603ACA9D'
    'encoder.onnx'='01BF5DC25539CA0CD5B1BD29296EA495977A6BA5F629DC4178277809D26E5E7D'
    'decoder.onnx'='BD695497BF1B22279B7626F5916C79226E1E244C84355F8DA7EDFD2D921D0072'
}
& $Python -I -c "import sys;sys.exit(0 if sys.version_info[:2]==(3,11) and sys.maxsize>2**32 else 1)"
if($LASTEXITCODE){throw 'Python 3.11 x64 required. Use -Python to specify python.exe.'}
New-Item -ItemType Directory -Path $models -Force | Out-Null
if($OfflineFolder){$ModelFolder=Join-Path $OfflineFolder 'models'}
foreach($name in $hashes.Keys){
    $file=Join-Path $models $name
    if(Test-Path -LiteralPath $file){
        if((Get-FileHash -LiteralPath $file).Hash -ne $hashes[$name]){throw "Existing model differs, left unchanged: $file"}
        continue
    }
    $temporary=Join-Path $models ([guid]::NewGuid().ToString('N')+'.tmp')
    try {
        if($ModelFolder){
            Copy-Item -LiteralPath (Join-Path $ModelFolder $name) -Destination $temporary
        } else {
            $uri="https://github.com/RapidAI/RapidLaTeXOCR/releases/download/v0.0.0/$name"
            Invoke-WebRequest -Uri $uri -OutFile $temporary -UseBasicParsing -TimeoutSec 420
        }
        if((Get-FileHash -LiteralPath $temporary).Hash -ne $hashes[$name]){throw "Model digest mismatch: $name"}
        [IO.File]::Move($temporary,$file)
    } finally { if(Test-Path -LiteralPath $temporary){Remove-Item -LiteralPath $temporary} }
}
if(!(Test-Path -LiteralPath $exe)){
    & $Python -I -m venv $runtime
    if($LASTEXITCODE){throw 'Virtual environment setup failed'}
}
$extra=@()
if($OfflineFolder){$extra=@('--no-index','--find-links',(Join-Path $OfflineFolder 'wheels'))}
& $exe -I -m pip install --disable-pip-version-check --require-hashes --only-binary=:all: --timeout 180 @extra -r $requirements
if($LASTEXITCODE){throw 'Formula dependency installation failed'}
& $exe -I -c "import matplotlib.mathtext,rapid_latex_ocr,onnxruntime"
if($LASTEXITCODE){throw 'Formula runtime verification failed'}
foreach($item in 'formula.py','formula-requirements.txt'){
    $from=Join-Path $PSScriptRoot "tools/$item"
    $to=Join-Path $Destination "tools/$item"
    if([IO.Path]::GetFullPath($from) -ne [IO.Path]::GetFullPath($to)){
        Copy-Item -LiteralPath $from -Destination $to
    }
}
Write-Output $exe
