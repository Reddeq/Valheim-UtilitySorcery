param([Parameter(Mandatory = $true)][string]$UnityEditor)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'unity/Reddeq-UtilitySorceryAssets'
$buildLock = [IO.File]::Open((Join-Path $root '.tools/SurfaceGlowBuild.lock'), [IO.FileMode]::OpenOrCreate,
    [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
$originals = @{}
try {
    # Same reference isolation as the existing offline shader/physics checks.
    foreach ($metadata in Get-ChildItem -LiteralPath (Join-Path $project 'Assets/Assemblies') -Filter '*.dll.meta') {
        $originals[$metadata.FullName] = [IO.File]::ReadAllBytes($metadata.FullName)
        $text = [Text.Encoding]::UTF8.GetString($originals[$metadata.FullName])
        if ($text.Contains('isExplicitlyReferenced:')) { $text = $text.Replace('isExplicitlyReferenced: 0', 'isExplicitlyReferenced: 1') }
        else { $text += "`nPluginImporter:`n  isExplicitlyReferenced: 1`n  validateReferences: 0`n" }
        [IO.File]::WriteAllText($metadata.FullName, $text, [Text.UTF8Encoding]::new($false))
    }
    $log = Join-Path $root '.tools/dream-veil-render.log'
    # The execute method enters a temporary Play Mode fixture and exits explicitly;
    # -quit here would terminate before the native resource teardown checks.
    $arguments = '-batchmode -force-d3d11 -projectPath "{0}" -executeMethod DreamVeilRenderChecks.Run -logFile "{1}"' -f $project, $log
    $process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Dream veil offline checks failed ($($process.ExitCode)); see $log" }
    Write-Output 'Dream veil offline rendering/resource checks passed. Valheim was not launched.'
}
finally {
    try { foreach ($metadata in $originals.Keys) { [IO.File]::WriteAllBytes($metadata, $originals[$metadata]) } }
    finally { $buildLock.Dispose() }
}
