param([Parameter(Mandatory = $true)][string]$UnityEditor, [switch]$Verify)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'unity/Reddeq-UtilitySorceryAssets'
$buildLock = [IO.File]::Open((Join-Path $root '.tools/SurfaceGlowBuild.lock'), [IO.FileMode]::OpenOrCreate,
    [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
$originals = @{}
$settings = Join-Path $project 'ProjectSettings/ProjectSettings.asset'
$originals[$settings] = [IO.File]::ReadAllBytes($settings)
try {
    # Valheim's global DisplayNameAttribute/Version conflict with Unity packages.
    # Isolate the shader build, then restore the existing import settings byte for byte.
    foreach ($metadata in Get-ChildItem -LiteralPath (Join-Path $project 'Assets/Assemblies') -Filter '*.dll.meta') {
        $originals[$metadata.FullName] = [IO.File]::ReadAllBytes($metadata.FullName)
        $text = [Text.Encoding]::UTF8.GetString($originals[$metadata.FullName])
        if ($text.Contains('isExplicitlyReferenced:')) {
            $text = $text.Replace('isExplicitlyReferenced: 0', 'isExplicitlyReferenced: 1')
        } else { $text += "`nPluginImporter:`n  isExplicitlyReferenced: 1`n  validateReferences: 0`n" }
        [IO.File]::WriteAllText($metadata.FullName, $text, [Text.UTF8Encoding]::new($false))
    }
    $log = Join-Path $root $(if ($Verify) { '.tools/surfaceglow-render.log' } else { '.tools/surfaceglow-unity.log' })
    $method = if ($Verify) { 'SurfaceGlowPreview.Verify' } else { 'SurfaceGlowBuild.Build' }
    $graphics = if ($Verify) { '-force-d3d11' } else { '-nographics' }
    $arguments = '-batchmode {0} -quit -projectPath "{1}" -executeMethod {2} -logFile "{3}"' -f $graphics, $project, $method, $log
    $process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    # Wait only for this editor; a detached console helper can outlive a failed batch run.
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Surface Glow Unity build failed ($($process.ExitCode)); see $log" }
    if (-not (Test-Path -LiteralPath (Join-Path $root 'assets/vfx/surfaceglow'))) { throw 'Surface Glow bundle is missing.' }
    Write-Output $(if ($Verify) { 'Surface Glow render checks passed.' } else { 'Surface Glow bundle built successfully.' })
}
finally {
    try { foreach ($metadata in $originals.Keys) { [IO.File]::WriteAllBytes($metadata, $originals[$metadata]) } }
    finally { $buildLock.Dispose() }
}
