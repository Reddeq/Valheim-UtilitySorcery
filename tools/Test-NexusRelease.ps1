#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Version, [switch]$AllowExisting)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($env:NEXUSMODS_API_KEY)) { throw 'Missing NEXUSMODS_API_KEY.' }
if ([string]::IsNullOrWhiteSpace($env:NEXUSMODS_FILE_ID) -or $env:NEXUSMODS_FILE_ID -notmatch '^[A-Za-z0-9_-]+$') {
    throw 'Missing or invalid NEXUSMODS_FILE_ID.'
}
# The public URL uses a game-scoped mod ID; API v3 uses a separate global ID.
# Resolve and verify the configured file belongs to this exact mod before upload.
$headers = @{ apikey = $env:NEXUSMODS_API_KEY; 'User-Agent' = 'UtilitySorcery-Release/1.0' }
function Read-Nexus([string]$Path) {
    try {
        $response = Invoke-RestMethod -Uri "https://api.nexusmods.com/v3$Path" -Headers $headers -Method Get -MaximumRedirection 0 -TimeoutSec 60
        if ($null -eq $response.data) { throw 'Missing response data.' }
        return $response.data
    } catch { throw "Nexus read-only preflight failed for $Path. Check the API key and configured IDs." }
}
$mod = Read-Nexus '/games/valheim/mods/5088'
if ([string]$mod.game_scoped_id -cne '5088' -or [string]::IsNullOrWhiteSpace($mod.id) -or
    $env:NEXUSMODS_MOD_ID -cnotin @('5088', [string]$mod.id)) {
    throw 'NEXUSMODS_MOD_ID does not identify Utility Sorcery on Valheim.'
}
$files = Read-Nexus "/mods/$($mod.id)/files"
if ($env:NEXUSMODS_FILE_ID -cnotin @($files.mod_files.id)) {
    throw 'NEXUSMODS_FILE_ID must be the API v3 mod file ID belonging to this mod, not an individual version ID.'
}
$versions = Read-Nexus "/mod-files/$($env:NEXUSMODS_FILE_ID)/versions"
if ($null -eq $versions.versions) { throw 'Nexus versions response is incomplete.' }
if ($Version -cin @($versions.versions.version)) {
    if (-not $AllowExisting) { throw "Nexus version $Version already exists. Verify it manually; no duplicate will be uploaded." }
    Write-Output "Nexus version $Version already exists; read-only validation only."
}
if ($env:GITHUB_OUTPUT) { "mod_id=$($mod.id)" | Out-File -LiteralPath $env:GITHUB_OUTPUT -Encoding utf8 -Append }
Write-Output 'Nexus mod and file identity verified.'
