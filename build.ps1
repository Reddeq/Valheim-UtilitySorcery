param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$RunChecks
)
$ErrorActionPreference = 'Stop'
$localSdk = Join-Path $PSScriptRoot '.tools/dotnet/dotnet.exe'
$dotnet = if (Test-Path $localSdk) { $localSdk } else { (Get-Command dotnet -ErrorAction Stop).Source }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
Push-Location $PSScriptRoot
try {
    & $dotnet run --project tools/LocalizationChecks/LocalizationChecks.csproj -c $Configuration -- $PSScriptRoot
    if ($LASTEXITCODE -ne 0) { throw 'Localization validation failed.' }
    & $dotnet build ReddeqsUtilitySorcery.csproj -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Mod build failed.' }
    if ($RunChecks) {
        & $dotnet run --project tests/FrameworkChecks.csproj -c $Configuration
        if ($LASTEXITCODE -ne 0) { throw 'Framework checks failed.' }
    }
}
finally { Pop-Location }
