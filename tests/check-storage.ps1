Set-Location (Join-Path $PSScriptRoot "..")
. ./windows-references.ps1
New-Item -ItemType Directory -Force _local_ | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo $ocrReferences /target:exe /out:_local_\StorageTest.exe /main:QuickShot.StorageTest /recurse:src\*.cs tests\StorageTest.cs /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll
if ($LASTEXITCODE) { throw "Compilation failed" }
& ./_local_/StorageTest.exe
if ($LASTEXITCODE) { throw "Storage regression" }
$root=Join-Path (Resolve-Path _local_).Path ("portable-"+[guid]::NewGuid().ToString('N'))
$ids=@()
try {
    foreach($name in @('便携 1','便携 2')){
        $dir=Join-Path $root $name
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        New-Item -ItemType File -Path (Join-Path $dir 'QuickShot.portable') | Out-Null
        $program=Join-Path $dir 'StorageTest.exe'
        Copy-Item -LiteralPath _local_/StorageTest.exe -Destination $program
        $ids+=& $program portable
        if($LASTEXITCODE){throw "Portable storage failed ($LASTEXITCODE)"}
    }
    if($ids.Count -ne 2 -or $ids[0] -eq $ids[1]){throw 'Instance collision'}
    Write-Host 'Installed root, portable settings, default output and isolated instances ok'
} finally {
    if((Test-Path -LiteralPath $root) -and ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($root)) -eq (Resolve-Path _local_).Path)){
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
