param([switch]$Native, [string]$ReportPath = (Join-Path $PSScriptRoot 'test-results.txt'))
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet restore .\MouseLock.Tests\MouseLock.Tests.csproj --configfile .\NuGet.Config
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    dotnet build .\MouseLock.Tests\MouseLock.Tests.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    $testArguments = @('.\MouseLock.Tests\bin\Release\net10.0-windows\MouseLock.Tests.dll', '--report', $ReportPath)
    if ($Native) { $testArguments += '--native' }
    dotnet @testArguments
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed. See the report.' }
}
finally { Pop-Location }
