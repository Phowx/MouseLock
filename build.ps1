param(
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'publish')
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet restore .\MouseLock.Tests\MouseLock.Tests.csproj --configfile .\NuGet.Config
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    dotnet build .\MouseLock.Tests\MouseLock.Tests.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    dotnet .\MouseLock.Tests\bin\Release\net10.0-windows\MouseLock.Tests.dll
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    dotnet publish .\MouseLock\MouseLock.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $OutputDirectory --configfile .\NuGet.Config
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    Write-Output "Ready: $(Join-Path $OutputDirectory 'MouseLock.exe')"
}
finally { Pop-Location }
