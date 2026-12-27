$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    & ./build.ps1
    if ($LASTEXITCODE) { throw 'Legacy compilation failed' }
    dotnet build -c Release -p:UseInstalledFramework=true
    if ($LASTEXITCODE) { throw 'SDK compilation failed' }
    foreach ($app in @('./QuickShot.exe','./bin/Release/net48/QuickShot.exe')) {
        & $app --selftest | Out-Host
        if ($LASTEXITCODE) { throw "Self-test failed: $app" }
    }
    & ./tests/build-review.ps1
    if ($LASTEXITCODE) { throw 'Review compilation failed' }
    & ./_local_/Review.exe --check | Out-Host
    if ($LASTEXITCODE) { throw 'Review regression' }
    foreach ($test in Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'check-*.ps1') {
        Write-Host $test.Name
        & $test.FullName
        if ($LASTEXITCODE) { throw "Regression: $($test.Name)" }
    }
} finally {
    Pop-Location
}
