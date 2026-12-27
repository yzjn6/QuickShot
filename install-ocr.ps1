$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$runtime=Join-Path $PSScriptRoot 'tools/ocr/runtime'
$python=Join-Path $runtime 'Scripts/python.exe'
if ((Test-Path $python) -and (Select-String -Path "$runtime/pyvenv.cfg" -Pattern "include-system-site-packages = true" -Quiet)) {
    & $python -I tools/text-ocr.py --check
    if ($LASTEXITCODE) { throw "Existing shared Python environment needs RapidOCR models" }
    return
}
if (!(Test-Path $python)) {
    python -m venv $runtime
    if ($LASTEXITCODE) { throw 'Python 3.11 venv required' }
}
& $python -I -m pip install --only-binary=:all: -r tools/ocr-requirements.txt
if ($LASTEXITCODE) { throw 'OCR package installation failed' }
& $python -I -c 'from rapidocr import RapidOCR; RapidOCR()'
if ($LASTEXITCODE) { throw 'OCR model setup failed' }
& $python -I tools/text-ocr.py --check
if ($LASTEXITCODE) { throw 'OCR runtime check failed' }

