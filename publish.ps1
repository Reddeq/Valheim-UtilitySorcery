#requires -Version 7.2
[CmdletBinding(DefaultParameterSetName='Publish')]
param(
    [ValidateSet('Both','Thunderstore','Hexium')][string]$Target = 'Both',
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')][string]$Version,
    [Parameter(ParameterSetName='Check')][switch]$Check,
    [Parameter(ParameterSetName='Prepare')][switch]$Prepare,
    [Parameter(ParameterSetName='Publish')][string]$PackagePath,
    [switch]$UseEnvironmentCredentials
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'tools/Publishing.ps1')
if ($UseEnvironmentCredentials -and -not $Check -and -not $PackagePath) { throw 'CI publishing requires a prebuilt archive.' }
if ($Version -and -not $Check -and -not $UseEnvironmentCredentials) { Set-PublishingVersion $PSScriptRoot $Version }
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'publish.config.json') -Raw | ConvertFrom-Json
$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
[xml]$project = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ReddeqsUtilitySorcery.csproj') -Raw
$currentVersion = [string]$project.Project.PropertyGroup[0].Version
$constants = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'src/Core/ModConstants.cs'))
$pluginVersion = [regex]::Match($constants, 'public const string PluginVersion = "([^"]+)";').Groups[1].Value
if ($manifest.name -cne $config.packageName -or $manifest.version_number -cne $currentVersion -or $pluginVersion -cne $currentVersion) {
    throw 'Package name or versions in manifest, csproj and ModConstants.cs do not match.'
}
if ($Version -and $Version -cne $currentVersion) { throw "Expected version $Version, but the project is $currentVersion. Check mode does not change versions." }
$Version = $currentVersion
$targets = if ($Target -eq 'Both') { @('Thunderstore','Hexium') } else { @($Target) }
$client = New-PublishingClient
try {
    if (-not $Prepare) {
        if ($UseEnvironmentCredentials) {
            $credentials = @{}
            foreach ($name in $targets) {
                $tokenName = if ($name -eq 'Thunderstore') { 'THUNDERSTORE_TOKEN' } else { 'HEXIUM_TOKEN' }
                $token = [Environment]::GetEnvironmentVariable($tokenName)
                if ([string]::IsNullOrWhiteSpace($token) -or $token.Trim() -notmatch '^[\x21-\x7E]{20,256}$') { throw "Missing or invalid $tokenName." }
                $credentials[$name] = ConvertTo-SecureString -String $token.Trim() -AsPlainText -Force
                $token = $null
                [Environment]::SetEnvironmentVariable($tokenName, $null)
            }
        } else {
            if (-not $IsWindows) { throw 'Local credentials require Windows DPAPI.' }
            $credentialsPath = Join-Path $PSScriptRoot '.tools/publishing/credentials.clixml'
            if (-not (Test-Path -LiteralPath $credentialsPath)) { throw 'Run setup-publishing.ps1 to import the tokens first.' }
            $credentials = Import-Clixml -LiteralPath $credentialsPath
        }
        # Preflight BOTH targets before performing any publication.
        foreach ($name in $targets) {
            if ($credentials[$name] -isnot [Security.SecureString]) { throw "Missing $name credential." }
            Test-PublishingAccess $client $name $config.$name $config.community $credentials[$name]
            $remote = Get-PublishedVersion $client $config.$name $config.packageName $Version
            Write-Output "$name version ${Version}: $(if ($remote) { 'already exists' } else { 'not published' })"
        }
    }
    if ($Check) { Write-Output 'Preflight complete. No archive was uploaded and no release was published.'; return }
    if (-not $PackagePath) {
        # Resolve existing ignored local settings for THIS process only, including Unity sync.
        $previousGame = $env:VALHEIM_INSTALL
        $previousBepinex = $env:BEPINEX_PATH
        try {
            $localPath = Join-Path $PSScriptRoot 'Build.local.props'
            if (Test-Path -LiteralPath $localPath) {
                [xml]$localProps = Get-Content -LiteralPath $localPath -Raw
                $managed = $localProps.SelectSingleNode('/Project/PropertyGroup/ValheimManagedPath')
                $bepinex = $localProps.SelectSingleNode('/Project/PropertyGroup/BepInExPath')
                if (-not $env:VALHEIM_INSTALL -and $managed) { $env:VALHEIM_INSTALL = Split-Path -Parent (Split-Path -Parent $managed.InnerText) }
                if (-not $env:BEPINEX_PATH -and $bepinex) { $env:BEPINEX_PATH = $bepinex.InnerText }
            }
            & (Join-Path $PSScriptRoot 'package.ps1') -Configuration Release
            Assert-PublishingDeployment $PSScriptRoot
        } finally { $env:VALHEIM_INSTALL=$previousGame; $env:BEPINEX_PATH=$previousBepinex }
        $PackagePath = Join-Path $PSScriptRoot "bin/Thunderstore/Reddeq-$($manifest.name)-$Version.zip"
    }
    $archive = Read-ReleaseArchive $PackagePath $config.packageName $Version
    Write-Output "Validated $($archive.Name) $Version, SHA256 $($archive.Hash)"
    if ($Prepare) { Write-Output "Prepared without publishing: $($archive.Path)"; return }
    # Serialize concurrent publishers, while receipt files preserve partial results across runs.
    $stateDirectory = Join-Path $PSScriptRoot 'bin/Publishing'
    [IO.Directory]::CreateDirectory($stateDirectory) | Out-Null
    try { $lock = [IO.File]::Open((Join-Path $stateDirectory 'publish.lock'), [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None) }
    catch { throw 'Another publication is running. Wait for it to finish.' }
    try {
        $failures = @()
        foreach ($name in $targets) {
            $platform = $config.$name
            $receiptPath = Join-Path $stateDirectory "$name-$($platform.namespace)-$($archive.Name)-$Version.json"
            try {
                Publish-ReleaseArchive $client $name $platform $config.community $credentials[$name] $archive $receiptPath
                $url = if ($name -eq 'Hexium') { "https://valheim.hexium.gg/mods/$($platform.namespace)/$($archive.Name)" }
                    else { "https://thunderstore.io/c/valheim/p/$($platform.namespace)/$($archive.Name)/" }
                Write-Output $url
            } catch { $failures += "$name`: $($_.Exception.Message)"; Write-Warning $failures[-1] }
        }
        if ($failures.Count) { throw ($failures -join [Environment]::NewLine) }
    } finally { $lock.Dispose() }
} finally { $client.Dispose() }
) { throw "Missing or invalid $tokenName." }
                $credentials[$name] = ConvertTo-SecureString -String $token.Trim() -AsPlainText -Force
                $token = $null
                [Environment]::SetEnvironmentVariable($tokenName, $null)
            }
        } else {
            if (-not $IsWindows) { throw 'Local credentials require Windows DPAPI.' }
            $credentialsPath = Join-Path $PSScriptRoot '.tools/publishing/credentials.clixml'
            if (-not (Test-Path -LiteralPath $credentialsPath)) { throw 'Run setup-publishing.ps1 to import the tokens first.' }
            $credentials = Import-Clixml -LiteralPath $credentialsPath
        }
        # Preflight BOTH targets before performing any publication.
        foreach ($name in $targets) {
            if ($credentials[$name] -isnot [Security.SecureString]) { throw "Missing encrypted $name credential." }
            Test-PublishingAccess $client $name $config.$name $config.community $credentials[$name]
            $remote = Get-PublishedVersion $client $config.$name $config.packageName $Version
            Write-Output "$name version ${Version}: $(if ($remote) { 'already exists' } else { 'not published' })"
        }
    }
    if ($Check) { Write-Output 'Preflight complete. No archive was uploaded and no release was published.'; return }
    if (-not $PackagePath) {
        # Resolve existing ignored local settings for THIS process only, including Unity sync.
        $previousGame = $env:VALHEIM_INSTALL
        $previousBepinex = $env:BEPINEX_PATH
        try {
            $localPath = Join-Path $PSScriptRoot 'Build.local.props'
            if (Test-Path -LiteralPath $localPath) {
                [xml]$localProps = Get-Content -LiteralPath $localPath -Raw
                $managed = $localProps.SelectSingleNode('/Project/PropertyGroup/ValheimManagedPath')
                $bepinex = $localProps.SelectSingleNode('/Project/PropertyGroup/BepInExPath')
                if (-not $env:VALHEIM_INSTALL -and $managed) { $env:VALHEIM_INSTALL = Split-Path -Parent (Split-Path -Parent $managed.InnerText) }
                if (-not $env:BEPINEX_PATH -and $bepinex) { $env:BEPINEX_PATH = $bepinex.InnerText }
            }
            & (Join-Path $PSScriptRoot 'package.ps1') -Configuration Release
            Assert-PublishingDeployment $PSScriptRoot
        } finally { $env:VALHEIM_INSTALL=$previousGame; $env:BEPINEX_PATH=$previousBepinex }
        $PackagePath = Join-Path $PSScriptRoot "bin/Thunderstore/Reddeq-$($manifest.name)-$Version.zip"
    }
    $archive = Read-ReleaseArchive $PackagePath $config.packageName $Version
    Write-Output "Validated $($archive.Name) $Version, SHA256 $($archive.Hash)"
    if ($Prepare) { Write-Output "Prepared without publishing: $($archive.Path)"; return }
    # Serialize concurrent publishers, while receipt files preserve partial results across runs.
    $stateDirectory = Join-Path $PSScriptRoot 'bin/Publishing'
    [IO.Directory]::CreateDirectory($stateDirectory) | Out-Null
    try { $lock = [IO.File]::Open((Join-Path $stateDirectory 'publish.lock'), [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None) }
    catch { throw 'Another publication is running. Wait for it to finish.' }
    try {
        $failures = @()
        foreach ($name in $targets) {
            $platform = $config.$name
            $receiptPath = Join-Path $stateDirectory "$name-$($platform.namespace)-$($archive.Name)-$Version.json"
            try {
                Publish-ReleaseArchive $client $name $platform $config.community $credentials[$name] $archive $receiptPath
                $url = if ($name -eq 'Hexium') { "https://valheim.hexium.gg/mods/$($platform.namespace)/$($archive.Name)" }
                    else { "https://thunderstore.io/c/valheim/p/$($platform.namespace)/$($archive.Name)/" }
                Write-Output $url
            } catch { $failures += "$name`: $($_.Exception.Message)"; Write-Warning $failures[-1] }
        }
        if ($failures.Count) { throw ($failures -join [Environment]::NewLine) }
    } finally { $lock.Dispose() }
} finally { $client.Dispose() }
