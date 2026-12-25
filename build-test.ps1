#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [string]$TestBepInEx = 'D:\Games\Gale\valheim\profiles\Test\BepInEx'
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'ReddeqsUtilitySorcery.csproj'
if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
    throw 'Place build-test.ps1 in the repository root, next to build.ps1.'
}

$localSdk = Join-Path $PSScriptRoot '.tools/dotnet/dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localSdk) {
    $localSdk
} else {
    (Get-Command dotnet -ErrorAction Stop).Source
}

# Use existing environment settings, with local machine defaults as fallback.
if (-not $env:VALHEIM_INSTALL) {
    $env:VALHEIM_INSTALL = 'D:\Program Files\Steam\steamapps\common\Valheim'
}
if (-not $env:BEPINEX_PATH) {
    $env:BEPINEX_PATH = $TestBepInEx
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'

if (-not (Test-Path -LiteralPath (Join-Path $TestBepInEx 'core/BepInEx.dll') -PathType Leaf)) {
    throw "Test profile not found: $TestBepInEx"
}
$destination = Join-Path $TestBepInEx 'plugins/Reddeq-UtilitySorcery/UtilitySorcery'

Push-Location $PSScriptRoot
try {
    Write-Host 'FAST TEST BUILD - all automated tests skipped' -ForegroundColor Cyan
    Write-Host "Deploy to: $destination"
    Write-Host ''

    # The existing MSBuild target installs the DLL and translations after Build.
    # Limit deployment to the selected test profile, not additional profiles.
    & $dotnet build $project -c $Configuration --nologo `
        "-p:TestProfilePluginPath=$destination" `
        '-p:AdditionalTestProfilePluginPaths='
    if ($LASTEXITCODE -ne 0) { throw 'Build or deployment failed.' }

    $built = Join-Path $PSScriptRoot "bin/$Configuration/netstandard2.1/UtilitySorcery.dll"
    $installed = Join-Path $destination 'UtilitySorcery.dll'
    if (-not (Test-Path -LiteralPath $built -PathType Leaf) -or
        -not (Test-Path -LiteralPath $installed -PathType Leaf)) {
        throw 'Built or installed DLL is missing.'
    }
    if ((Get-FileHash -LiteralPath $built -Algorithm SHA256).Hash -cne
        (Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash) {
        throw 'Installed DLL does not match the compiled DLL.'
    }
    Write-Host ''
    Write-Host 'SUCCESS: Test profile updated.' -ForegroundColor Green
    Write-Host $installed
}
finally {
    Pop-Location
}
