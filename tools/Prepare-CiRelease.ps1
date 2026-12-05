#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ArchiveDirectory,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [string]$ExpectedHash
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Publishing.ps1')
$root = Split-Path -Parent $PSScriptRoot
$manifest = Get-Content -LiteralPath (Join-Path $root 'manifest.json') -Raw | ConvertFrom-Json
if ($manifest.version_number -cne $Version) { throw 'Requested release version differs from manifest.' }
$directory = (Resolve-Path -LiteralPath $ArchiveDirectory).Path
$zip = Join-Path $directory "Reddeq-$($manifest.name)-$Version.zip"
$archive = Read-ReleaseArchive $zip $manifest.name $Version
$sidecar = (Get-Content -LiteralPath "$zip.sha256" -Raw).Trim()
if ($sidecar -cnotmatch '^([a-f0-9]{64})  ([A-Za-z0-9_.-]+\.zip)$') { throw 'Invalid checksum sidecar.' }
if ($Matches[1] -ine $archive.Hash -or $Matches[2] -cne [IO.Path]::GetFileName($zip)) { throw 'Archive checksum differs from build artifact.' }
if ($ExpectedHash -and $archive.Hash -ine $ExpectedHash) { throw 'Archive differs from the release preparation job.' }

# Release notes come from the same tested archive, not from a moving branch.
$readerZip = [IO.Compression.ZipFile]::OpenRead($archive.Path)
try {
    $entry = $readerZip.GetEntry('CHANGELOG.md')
    if (-not $entry) { throw 'Changelog missing from archive.' }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { $changelog = $reader.ReadToEnd() } finally { $reader.Dispose() }
} finally { $readerZip.Dispose() }
$pattern = '(?ms)^## ' + [regex]::Escape($Version) + '(?=\s|$)[^\r\n]*\r?\n(.*?)(?=^## |\z)'
$match = [regex]::Match($changelog, $pattern)
if (-not $match.Success -or [string]::IsNullOrWhiteSpace($match.Groups[1].Value)) { throw 'Current release notes missing.' }
$notes = $match.Groups[1].Value.Trim()
$notesPath = Join-Path $directory 'release-notes.md'
[IO.File]::WriteAllText($notesPath, $notes + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
if ($env:GITHUB_OUTPUT) {
    $delimiter = [guid]::NewGuid().ToString('N')
    @("sha=$($archive.Hash)", "zip_name=$([IO.Path]::GetFileName($zip))", "notes<<$delimiter", $notes, $delimiter) |
        Out-File -LiteralPath $env:GITHUB_OUTPUT -Encoding utf8 -Append
}
Write-Output "Validated $Version, SHA256 $($archive.Hash)."
