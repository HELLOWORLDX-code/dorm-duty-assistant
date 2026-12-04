$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ($env:OS -ne 'Windows_NT') { throw 'This WPF build requires Windows.' }
Push-Location -LiteralPath $root
try {
    $sdk = & dotnet --version
    if ($LASTEXITCODE -ne 0 -or $sdk -notmatch '^10\.') { throw 'Install the .NET 10 SDK before building.' }
    & dotnet restore DormDutyAssistant.slnx --configfile NuGet.Config
    if ($LASTEXITCODE -ne 0) { throw 'Dependency restore failed.' }
    & dotnet build DormDutyAssistant.slnx -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    & dotnet run --project tests/DormDuty.Core.Tests -c Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Core tests failed.' }
    & dotnet publish src/DormDuty.App -c Release -r win-x64 --self-contained true --no-restore -o release
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    $app = Join-Path $root 'release\DutyRoster.exe'
    $test = Start-Process -FilePath $app -ArgumentList '--self-test' -WindowStyle Hidden -PassThru
    if (-not $test.WaitForExit(60000)) {
        Stop-Process -Id $test.Id -Force
        throw 'Isolated UI self-test timed out.'
    }
    if ($test.ExitCode -ne 0) { throw 'UI self-test failed; inspect release/self-test-result.json.' }
    $report = Get-Content -LiteralPath 'release\self-test-result.json' -Raw | ConvertFrom-Json
    if (-not $report.Passed) { throw 'UI self-test report failed.' }
    Write-Output ('Build verified. UI checks: ' + $report.Checks.Count)
    Get-FileHash -LiteralPath $app -Algorithm SHA256
}
finally { Pop-Location }
