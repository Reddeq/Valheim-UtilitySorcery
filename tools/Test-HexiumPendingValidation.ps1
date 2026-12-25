#requires -Version 7.2
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Publishing.ps1')

# Network-free regression tests. All store requests are replaced by deterministic mocks.
$script:requests = 0
$script:hidden = $true
$script:visible = $false
$script:verified = 0
function Get-PublishedVersion {
    param($Client, $Platform, $Name, $Version)
    if ($script:visible) { return @{ download_url='https://example.invalid/release.zip' } }
    return $null
}
function Invoke-PublishingApi {
    param($Client, $Repository, $Path, $Method, $Token, $Body)
    $script:requests++
    if ($Path -eq '/api/experimental/usermedia/initiate-upload/') {
        return @{ Status=201; Data=@{ user_media=@{uuid='11111111-1111-1111-1111-111111111111'}; upload_urls=@(@{offset=0;length=$script:archive.Length;part_number=1}) } }
    }
    if ($Path -like '*/finish-upload/') { return @{ Status=200 } }
    if ($Path -eq '/api/experimental/submission/submit/') {
        return @{ Status=201; Data=[pscustomobject]@{ hidden=$script:hidden; package_version=@{ namespace='Isekaiheim';name='Utility_Sorcery';version_number='0.15.2';download_url='https://example.invalid/release.zip' } } }
    }
    throw "Unexpected mock API call: $Path"
}
function Send-PublishingChunk { param($Client,$Part,$Stream) return @{part_number=1;etag='mock'} }
function Start-Sleep { param($Seconds) }
function Test-RemoteArchive { param($Client,$Url,$Hash,$LocalArchivePath,[switch]$AllowHexiumRepack) $script:verified++ }
function Assert-True { param([bool]$Condition,[string]$Message) if (-not $Condition) { throw $Message } }

$dir = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
New-Item -ItemType Directory -Path $dir | Out-Null
try {
    $file = Join-Path $dir 'release.zip'
    [IO.File]::WriteAllBytes($file, [byte[]]@(1,2,3,4))
    $script:archive = @{ Path=$file; Name='Utility_Sorcery'; Version='0.15.2'; Length=4; Hash=(Get-FileHash $file -Algorithm SHA256).Hash }
    $platform = @{namespace='Isekaiheim';repository='https://example.invalid';categories=@('Client & Server')}
    $token = ConvertTo-SecureString 'mock-token' -AsPlainText -Force
    $receipt = Join-Path $dir 'receipt.json'
    Publish-ReleaseArchive $null 'Hexium' $platform 'valheim' $token $script:archive $receipt
    Assert-True ((Get-Content $receipt -Raw | ConvertFrom-Json).status -eq 'pending_validation') 'Hidden submission must be pending.'
    Assert-True ($script:requests -eq 3 -and $script:verified -eq 0) 'Hidden submission must not verify or resubmit.'
    Publish-ReleaseArchive $null 'Hexium' $platform 'valheim' $token $script:archive $receipt
    Assert-True ($script:requests -eq 3) 'Pending retry must not upload again.'
    $script:visible = $true
    Publish-ReleaseArchive $null 'Hexium' $platform 'valheim' $token $script:archive $receipt
    Assert-True ((Get-Content $receipt -Raw | ConvertFrom-Json).status -eq 'verified') 'Visible retry must verify the archive.'
    Assert-True ($script:requests -eq 3 -and $script:verified -eq 1) 'Visible retry must not upload again.'

    $script:visible = $false
    $script:hidden = $false
    $receipt = Join-Path $dir 'receipt-no-hidden.json'
    Publish-ReleaseArchive $null 'Hexium' $platform 'valheim' $token $script:archive $receipt
    Assert-True ((Get-Content $receipt -Raw | ConvertFrom-Json).status -eq 'pending_validation') 'Accepted but unreadable Hexium version must be pending.'
    Assert-True ($script:requests -eq 6 -and $script:verified -eq 1) 'Unreadable version must not claim verification.'
    $saved = Get-Content $receipt -Raw | ConvertFrom-Json
    $saved.status = 'uncertain'
    $saved | ConvertTo-Json | Set-Content $receipt
    $blocked = $false
    try { Publish-ReleaseArchive $null 'Hexium' $platform 'valheim' $token $script:archive $receipt } catch { $blocked = $_.Exception.Message -like '*still uncertain*' }
    Assert-True ($blocked -and $script:requests -eq 6) 'Unconfirmed submissions must fail closed.'

    $env:TARGET_GITHUB = 'true'
    $env:TARGET_TS = 'false'
    $env:TARGET_HEX = 'true'
    $env:TARGET_NEXUS = 'false'
    $env:HEXIUM_PENDING = 'true'
    $notes = Join-Path $dir 'notes.md'
    '- Mock release note.' | Set-Content $notes
    & (Join-Path $PSScriptRoot 'Send-DiscordRelease.ps1') -Version '0.15.2' -NotesPath $notes -Preview
    $embed = (Get-Content (Join-Path $dir 'discord-preview.json') -Raw | ConvertFrom-Json).embeds[0]
    Assert-True (@($embed.fields | Where-Object { $_.name -like '*pending*' -or $_.value -like '*manual validation*' }).Count -eq 0) 'Discord must not expose internal moderation status.'
    Assert-True (@($embed.fields | Where-Object { $_.name -eq 'Download' -and $_.value.Contains('[Hexium](https://valheim.hexium.gg/mods/Isekaiheim/Utility_Sorcery)') }).Count -eq 1) 'Discord must include the Hexium mod-page link even while moderation is pending.'
    Write-Output 'PASS: Hexium moderation, retry safety and Discord preview.'
} finally { Remove-Item -LiteralPath $dir -Recurse -Force }
