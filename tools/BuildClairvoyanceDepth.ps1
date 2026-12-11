param([Parameter(Mandatory=$true)][string]$UnityEditor)
$ErrorActionPreference='Stop'
if (-not (Test-Path -LiteralPath $UnityEditor -PathType Leaf)) { throw "Unity editor not found: $UnityEditor" }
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
    $bundle=Join-Path $root 'assets/vfx/clairvoyance_depth'
    $started=[DateTime]::UtcNow
    Write-Host "Building Clairvoyance Depth shader with Unity: $UnityEditor"
    Write-Host "Unity log: $log"
    $process=Start-Process -FilePath $UnityEditor -ArgumentList $args -WindowStyle Hidden -PassThru -Wait
    if($process.ExitCode -ne 0) {
        if(Test-Path -LiteralPath $log){ Get-Content -LiteralPath $log -Tail 50 | Write-Host }
        throw "Unity shader build failed ($($process.ExitCode)): $log"
    }
    if(-not (Test-Path -LiteralPath $bundle -PathType Leaf)){
        if(Test-Path -LiteralPath $log){ Get-Content -LiteralPath $log -Tail 50 | Write-Host }
        throw "Clairvoyance Depth bundle is missing: $bundle"
    }
    $asset=Get-Item -LiteralPath $bundle
    if($asset.Length -le 0 -or $asset.LastWriteTimeUtc -lt $started.AddSeconds(-2)){
        throw "Clairvoyance Depth bundle is empty or was not rebuilt: $bundle. See $log"
    }
    Write-Host "Clairvoyance Depth bundle built: $bundle ($($asset.Length) bytes). Rebuild UtilitySorcery.dll to embed it."
}
finally {
    try { foreach($key in $originals.Keys){ [IO.File]::WriteAllBytes($key,$originals[$key]) } }
    finally { $buildLock.Dispose() }
}
