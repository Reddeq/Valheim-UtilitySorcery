#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$ThunderstoreTokenFile,
    [Parameter(Mandatory)][string]$HexiumTokenFile
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Credential setup requires Windows DPAPI.' }
$credentials = @{}
foreach ($entry in @{
    Thunderstore = $ThunderstoreTokenFile
    Hexium = $HexiumTokenFile
}.GetEnumerator()) {
    $token = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $entry.Value).Path).Trim()
    if ($token -notmatch '^[\x21-\x7E]{20,256}$') { throw "Invalid token file format for $($entry.Key)." }
    $credentials[$entry.Key] = ConvertTo-SecureString -String $token -AsPlainText -Force
    $token = $null
}
$directory = Join-Path $PSScriptRoot '.tools/publishing'
[IO.Directory]::CreateDirectory($directory) | Out-Null
$path = Join-Path $directory 'credentials.clixml'
$credentials | Export-Clixml -LiteralPath "$path.tmp"
Move-Item -LiteralPath "$path.tmp" -Destination $path -Force
$restored = Import-Clixml -LiteralPath $path
foreach ($name in @('Thunderstore', 'Hexium')) {
    if ($restored[$name] -isnot [Security.SecureString]) { throw "Encrypted credential verification failed: $name" }
}
Write-Output 'Both tokens saved with Windows DPAPI for this Windows account and machine. Source files were preserved.'
Write-Output 'Run: ./publish.ps1 -Check'
