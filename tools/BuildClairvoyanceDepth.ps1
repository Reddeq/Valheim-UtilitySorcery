param([Parameter(Mandatory=$true)][string]$UnityEditor)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$project=Join-Path $root 'unity/Reddeq-UtilitySorceryAssets'
$log=Join-Path $root '.tools/clairvoyance-depth-unity.log'
$dir=Join-Path $root '.tools'
[IO.Directory]::CreateDirectory($dir) | Out-Null
$settings=Join-Path $project 'ProjectSettings/ProjectSettings.asset'
$originals=@{}
$originals[$settings]=[IO.File]::ReadAllBytes($settings)
$buildLock=[IO.File]::Open((Join-Path $root '.tools/SurfaceGlowBuild.lock'), [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
try {
    # Preserve game assembly import flags, as in BuildSurfaceGlow.ps1.
    foreach($meta in Get-ChildItem -LiteralPath (Join-Path $project 'Assets/Assemblies') -Filter '*.dll.meta') {
        $originals[$meta.FullName]=[IO.File]::ReadAllBytes($meta.FullName)
        $txt=[Text.Encoding]::UTF8.GetString($originals[$meta.FullName])
        if($txt.Contains('isExplicitlyReferenced:')) {
            $txt=$txt.Replace('isExplicitlyReferenced: 0','isExplicitlyReferenced: 1')
        } else { $txt+="`nPluginImporter:`n  isExplicitlyReferenced: 1`n  validateReferences: 0`n" }
        [IO.File]::WriteAllText($meta.FullName,$txt,[Text.UTF8Encoding]::new($false))
    }
    $args='-batchmode -nographics -quit -projectPath "{0}" -executeMethod ClairvoyanceDepthBuild.Build -logFile "{1}"' -f $project,$log
    $process=Start-Process -FilePath $UnityEditor -ArgumentList $args -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if($process.ExitCode -ne 0) { throw "Unity shader build failed ($($process.ExitCode)): $log" }
    $bundle=Join-Path $root 'assets/vfx/clairvoyance_depth'
    if(-not (Test-Path -LiteralPath $bundle)){ throw 'Clairvoyance Depth bundle is missing' }
    Write-Output "Clairvoyance Depth bundle built: $bundle. Rebuild UtilitySorcery.dll to embed it."
}
finally {
    try { foreach($key in $originals.Keys){ [IO.File]::WriteAllBytes($key,$originals[$key]) } }
    finally { $buildLock.Dispose() }
}
