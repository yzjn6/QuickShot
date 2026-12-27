Set-Location (Join-Path $PSScriptRoot "..")
. ./windows-references.ps1
New-Item -ItemType Directory -Force _local_ | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo $ocrReferences /target:exe /out:_local_\FormulaTest.exe /main:QuickShot.FormulaTest /recurse:src\*.cs tests\FormulaTest.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
if ($LASTEXITCODE) { throw "Compilation failed" }
$folder=if($env:QUICKSHOT_FORMULA){$env:QUICKSHOT_FORMULA}else{Join-Path (Get-Location) 'tools/formula'}
if(!(Test-Path -LiteralPath "$folder/runtime/Scripts/python.exe")){throw 'Run install-formula.ps1 or set QUICKSHOT_FORMULA'}
& ./_local_/FormulaTest.exe $folder @args
if ($LASTEXITCODE) { throw "Formula regression" }
