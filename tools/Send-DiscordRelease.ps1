#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$NotesPath,
    [switch]$Preview
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid release version.' }
$notes = (Get-Content -LiteralPath $NotesPath -Raw).Trim()
$links = @()
if ($env:TARGET_GITHUB -eq 'true') { $links += "[GitHub Releases](https://github.com/Reddeq/Valheim-UtilitySorcery/releases/tag/v$Version)" }
if ($env:TARGET_TS -eq 'true') { $links += '[Thunderstore](https://thunderstore.io/c/valheim/p/isekaiheim/Utility_Sorcery/)' }
$hexiumPending = $env:TARGET_HEX -eq 'true' -and $env:HEXIUM_PENDING -eq 'true'
if ($env:TARGET_HEX -eq 'true' -and -not $hexiumPending) { $links += '[Hexium](https://valheim.hexium.gg/mods/Isekaiheim/Utility_Sorcery)' }
if ($env:TARGET_NEXUS -eq 'true') { $links += '[Nexus Mods](https://www.nexusmods.com/valheim/mods/5088)' }
if (-not $links.Count -and -not $hexiumPending) { throw 'No successful publication destinations selected.' }

$multiplayer = [regex]::Match($notes, '(?im)^\s*\*\*Multiplayer:\*\*\s*(.+)$')
$body = [regex]::Replace($notes, '(?im)^\s*\*\*Multiplayer:\*\*\s*.+$', '').Trim()
$body = [regex]::Replace($body, '(?m)^[-*]\s+', '• ')
# Discord allows 4096 characters in an embed description and 6000 total.
# Keep complete change lines where possible, and direct readers to the release pages.
$limit = 3600
if ($body.Length -gt $limit) {
    $cut = $body.LastIndexOf([char]10, $limit)
    if ($cut -lt 1) { $cut = $limit }
    $body = $body.Substring(0, $cut).TrimEnd() + "\n\n*More changes on the release pages.*".Replace('\n', [string][char]10)
}
$fields = @()
if ($links.Count) { $fields += @{ name = 'Download'; value = ($links -join '  •  '); inline = $false } }
if ($hexiumPending) {
    $fields += @{ name = 'Hexium — pending validation'; value = 'The archive has been submitted. This version will become available after manual validation on Hexium.'; inline = $false }
}
if ($multiplayer.Success) {
    $warning = $multiplayer.Groups[1].Value.Trim()
    if ($warning.Length -gt 1000) { $warning = $warning.Substring(0, 997) + '...' }
    $fields = @(@{ name = 'Multiplayer'; value = $warning; inline = $false }) + $fields
}
$commit = $env:GITHUB_SHA
if ($commit -notmatch '^[a-f0-9]{40}$') { $commit = 'main' }
$icon = "https://raw.githubusercontent.com/Reddeq/Valheim-UtilitySorcery/$commit/icon.png"
$heading = "Utility Sorcery v$Version"
# Preserve the release's subtitle when present in the version heading.
$changelog = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../CHANGELOG.md') -Raw
$match = [regex]::Match($changelog, '(?m)^## ' + [regex]::Escape($Version) + '[ \t]+([^\r\n]+)')
if ($match.Success) { $heading += ' ' + $match.Groups[1].Value.Trim() }
if ($heading.Length -gt 256) { $heading = $heading.Substring(0, 253) + '...' }
$embed = @{
    author = @{ name = 'UTILITY SORCERY • UPDATE'; icon_url = $icon }
    title = $heading
    description = "**What's new**" + [char]10 + [char]10 + $body
    color = 0x9765E8
    thumbnail = @{ url = $icon }
    fields = $fields
    footer = @{ text = 'Utility Sorcery • A gift from the Allfather.' }
    timestamp = [DateTime]::UtcNow.ToString('o')
}
$payload = @{ allowed_mentions = @{ parse = @() }; embeds = @($embed) } | ConvertTo-Json -Depth 8 -Compress
if ($Preview) {
    $payload | Set-Content -LiteralPath (Join-Path (Split-Path -Parent $NotesPath) 'discord-preview.json') -Encoding utf8
    Write-Output 'Discord embed preview generated locally; no message sent.'
    return
}
if ($env:GITHUB_EVENT_NAME -cne 'workflow_dispatch' -or $env:GITHUB_REF -cne 'refs/heads/main' -or $env:RELEASE_LIVE -cne 'true') {
    throw 'Discord sending requires an explicitly confirmed live main release.'
}
if ([int]$env:GITHUB_RUN_ATTEMPT -gt 1) { throw 'Check Discord before retrying an announcement to avoid duplicate posts.' }
if ($env:DISCORD_WEBHOOK_URL -notmatch '^https://(?:discord\.com|discordapp\.com)/api/webhooks/\d+/[A-Za-z0-9_-]+$') { throw 'Missing or invalid Discord webhook URL.' }
try {
    Invoke-RestMethod -Uri $env:DISCORD_WEBHOOK_URL -Method Post -ContentType 'application/json' -Body ([Text.Encoding]::UTF8.GetBytes($payload)) -MaximumRedirection 0 -TimeoutSec 60 | Out-Null
} catch { throw 'Discord announcement request failed; check the channel before retrying.' }
