param([Parameter(Mandatory = $true)][string]$UnityEditor)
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
    # Match the existing isolated Unity checks, preserving importer settings.
    foreach ($metadata in Get-ChildItem -LiteralPath (Join-Path $project 'Assets/Assemblies') -Filter '*.dll.meta') {
        $originals[$metadata.FullName] = [IO.File]::ReadAllBytes($metadata.FullName)
        $text = [Text.Encoding]::UTF8.GetString($originals[$metadata.FullName])
        if ($text.Contains('isExplicitlyReferenced:')) { $text = $text.Replace('isExplicitlyReferenced: 0', 'isExplicitlyReferenced: 1') }
        else { $text += "`nPluginImporter:`n  isExplicitlyReferenced: 1`n  validateReferences: 0`n" }
        [IO.File]::WriteAllText($metadata.FullName, $text, [Text.UTF8Encoding]::new($false))
    }
    $log = Join-Path $root '.tools/dream-resume-physics.log'
    $arguments = '-batchmode -nographics -quit -projectPath "{0}" -executeMethod DreamResumeChecks.Verify -logFile "{1}"' -f $project, $log
    $process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Dream resume physics checks failed ($($process.ExitCode)); see $log" }
    Write-Output 'Dream resume native PhysX checks passed.'
}
finally {
    try { foreach ($metadata in $originals.Keys) { [IO.File]::WriteAllBytes($metadata, $originals[$metadata]) } }
    finally { $buildLock.Dispose() }
}