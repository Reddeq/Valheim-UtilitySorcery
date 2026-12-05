#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$WorkDirectory
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'CI dependency setup currently supports Windows runners.' }

$root = Split-Path -Parent $PSScriptRoot
$manifest = Get-Content -LiteralPath (Join-Path $root 'manifest.json') -Raw | ConvertFrom-Json
$work = [IO.Path]::GetFullPath($WorkDirectory)
$steam = Join-Path $work 'steamcmd'
$game = Join-Path $work 'valheim'
$mods = Join-Path $work 'mods'
foreach ($dir in @($steam, $game, $mods)) {
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
}

$steamExe = Join-Path $steam 'steamcmd.exe'
if (-not (Test-Path -LiteralPath $steamExe)) {
    $zip = Join-Path $work 'steamcmd.zip'
    Invoke-WebRequest -Uri 'https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip' -OutFile $zip
    Expand-Archive -LiteralPath $zip -DestinationPath $steam -Force
}

# Public Windows dedicated-server app; no personal Steam account is needed.
# Bootstrap the client separately so its initial self-update does not race app installation.
# The initial SteamCMD self-update can exit nonzero even after installing the new client.
# Require a subsequent clean invocation, not the bootstrapper's first exit code.
for ($attempt = 1; $attempt -le 3; $attempt++) {
    $bootstrap = Start-Process -FilePath $steamExe -WorkingDirectory $steam -ArgumentList '+quit' -Wait -PassThru -NoNewWindow
    if ($bootstrap.ExitCode -eq 0) { break }
    Write-Warning "SteamCMD bootstrap attempt $attempt returned exit $($bootstrap.ExitCode)."
    if ($attempt -eq 3) { throw "SteamCMD did not complete a clean bootstrap after three attempts." }
    Start-Sleep -Seconds 5
}
for ($attempt = 1; $attempt -le 3; $attempt++) {
    Write-Output "Installing dedicated server (attempt $attempt/3)."
    $process = Start-Process -FilePath $steamExe -WorkingDirectory $steam -ArgumentList (
        '+@ShutdownOnFailedCommand 1 +@NoPromptForPassword 1 +@sSteamCmdForcePlatformType windows +force_install_dir "{0}" +login anonymous +app_info_update 1 +app_info_print 896660 +app_update 896660 validate +quit' -f $game
    ) -Wait -PassThru -NoNewWindow
    if ($process.ExitCode -eq 0 -and (Test-Path (Join-Path $game 'valheim_server_Data/Managed/assembly_valheim.dll'))) { break }
    if ($attempt -eq 3) { throw "SteamCMD did not install the dedicated-server assemblies after three attempts (exit $($process.ExitCode))." }
    Start-Sleep -Seconds (10 * $attempt)
}

# Existing build scripts expect the client directory name. Use the actual
# server assemblies without altering the installed files or committing them.
$serverData = Join-Path $game 'valheim_server_Data'
$clientData = Join-Path $game 'valheim_Data'
if (-not (Test-Path (Join-Path $serverData 'Managed/assembly_valheim.dll'))) {
    throw 'Dedicated-server managed assemblies were not downloaded.'
}
if (-not (Test-Path -LiteralPath $clientData)) {
    New-Item -ItemType Junction -Path $clientData -Target $serverData | Out-Null
}

function Get-ModArchive([string]$Prefix) {
    $dependencies = @($manifest.dependencies | Where-Object { $_.StartsWith("$Prefix-") })
    if ($dependencies.Count -ne 1 -or $dependencies[0] -notmatch '^([A-Za-z0-9_]+)-([A-Za-z0-9_]+)-(\d+\.\d+\.\d+)$') {
        throw "Expected one pinned dependency for $Prefix."
    }
    $owner, $name, $version = $Matches[1], $Matches[2], $Matches[3]
    $archive = Join-Path $mods "$owner-$name-$version.zip"
    $destination = Join-Path $mods "$owner-$name-$version"
    Invoke-WebRequest -Uri "https://thunderstore.io/package/download/$owner/$name/$version/" -OutFile $archive
    Expand-Archive -LiteralPath $archive -DestinationPath $destination -Force
    return $destination
}

$pack = Get-ModArchive 'denikson-BepInExPack_Valheim'
$core = @(Get-ChildItem -LiteralPath $pack -Recurse -File -Filter 'BepInEx.dll' |
    Where-Object { $_.Directory.Name -eq 'core' })
if ($core.Count -ne 1) { throw 'Expected exactly one BepInEx core directory in the pack.' }
$bepinex = $core[0].Directory.Parent.FullName
$jotunnPack = Get-ModArchive 'ValheimModding-Jotunn'
$jotunn = @(Get-ChildItem -LiteralPath $jotunnPack -Recurse -File -Filter 'Jotunn.dll')
if ($jotunn.Count -ne 1) { throw 'Expected exactly one Jotunn.dll in its package.' }
$plugin = Join-Path $bepinex 'plugins/ValheimModding-Jotunn'
New-Item -ItemType Directory -Path $plugin -Force | Out-Null
Copy-Item -LiteralPath $jotunn[0].FullName -Destination (Join-Path $plugin 'Jotunn.dll') -Force

# Fail explicitly on missing client-side references rather than making fake DLLs.
[xml]$project = Get-Content -LiteralPath (Join-Path $root 'ReddeqsUtilitySorcery.csproj') -Raw
foreach ($reference in $project.SelectNodes('//Reference/HintPath')) {
    $path = $reference.InnerText.Replace('$(ValheimManagedPath)', (Join-Path $clientData 'Managed')).Replace('$(BepInExPath)', $bepinex).Replace('$(JotunnPath)', (Join-Path $plugin 'Jotunn.dll'))
    if ($path -match '\$\(' -or -not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing or unresolved build dependency: $path"
    }
}

if (-not $env:GITHUB_ENV) { throw 'GITHUB_ENV is not set; run this script in GitHub Actions.' }
"VALHEIM_INSTALL=$game" | Out-File -LiteralPath $env:GITHUB_ENV -Encoding utf8 -Append
"BEPINEX_PATH=$bepinex" | Out-File -LiteralPath $env:GITHUB_ENV -Encoding utf8 -Append
Write-Output 'CI dependencies prepared.'
