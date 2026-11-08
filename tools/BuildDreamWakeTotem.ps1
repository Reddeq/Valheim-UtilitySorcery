param([Parameter(Mandatory = $true)][string]$UnityEditor, [switch]$Verify)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'unity/Reddeq-UtilitySorceryAssets'
[IO.Directory]::CreateDirectory((Join-Path $root '.tools')) | Out-Null
$buildLock = [IO.File]::Open((Join-Path $root '.tools/SurfaceGlowBuild.lock'), [IO.FileMode]::OpenOrCreate,
    [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
$originals = @{}
$settings = Join-Path $project 'ProjectSettings/ProjectSettings.asset'
$originals[$settings] = [IO.File]::ReadAllBytes($settings)
try {
    # Match the existing shader workflow; isolate native Valheim assemblies during import.
    foreach ($metadata in Get-ChildItem -LiteralPath (Join-Path $project 'Assets/Assemblies') -Filter '*.dll.meta') {
        $originals[$metadata.FullName] = [IO.File]::ReadAllBytes($metadata.FullName)
        $text = [Text.Encoding]::UTF8.GetString($originals[$metadata.FullName])
        if ($text.Contains('isExplicitlyReferenced:')) { $text = $text.Replace('isExplicitlyReferenced: 0', 'isExplicitlyReferenced: 1') }
        else { $text += "`nPluginImporter:`n  isExplicitlyReferenced: 1`n  validateReferences: 0`n" }
        [IO.File]::WriteAllText($metadata.FullName, $text, [Text.UTF8Encoding]::new($false))
    }
    $log = Join-Path $root $(if ($Verify) { '.tools/dream-waketotem-render.log' } else { '.tools/dream-waketotem-build.log' })
    $method = if ($Verify) { 'DreamWakeTotemBuild.Verify' } else { 'DreamWakeTotemBuild.Build' }
    $graphics = if ($Verify) { '-force-d3d11' } else { '-nographics' }
    $arguments = '-batchmode {0} -quit -projectPath "{1}" -executeMethod {2} -logFile "{3}"' -f $graphics, $project, $method, $log
    $process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Wake totem operation failed ($($process.ExitCode)); see $log" }
    if (-not (Test-Path -LiteralPath (Join-Path $root 'assets/dreams/waketotem'))) { throw 'Wake totem bundle missing.' }
    Write-Output $(if ($Verify) { 'Wake totem GPU checks passed.' } else { 'Wake totem bundle built.' })
}
finally {
    try { foreach ($metadata in $originals.Keys) { [IO.File]::WriteAllBytes($metadata, $originals[$metadata]) } }
    finally { $buildLock.Dispose() }
}
