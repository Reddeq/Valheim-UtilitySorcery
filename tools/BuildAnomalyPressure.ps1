param([Parameter(Mandatory=$true)][string]$UnityEditor)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$project=Join-Path $root 'unity/Reddeq-UtilitySorceryAssets'
$log=Join-Path $root '.tools/anomalypressure-unity.log'
$dir=Join-Path $root '.tools'
[IO.Directory]::CreateDirectory($dir) | Out-Null
$settings=Join-Path $project 'ProjectSettings/ProjectSettings.asset'
$originals=@{}
$originals[$settings]=[IO.File]::ReadAllBytes($settings)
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
    $args='-batchmode -nographics -quit -projectPath "{0}" -executeMethod AnomalyPressureBuild.Build -logFile "{1}"' -f $project,$log
    $process=Start-Process -FilePath $UnityEditor -ArgumentList $args -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if($process.ExitCode -ne 0) { throw "Unity shader build failed ($($process.ExitCode)): $log" }
    $bundle=Join-Path $root 'assets/vfx/anomalypressure'
    if(-not (Test-Path -LiteralPath $bundle)){ throw 'AnomalyPressure bundle is missing' }
    Write-Output "AnomalyPressure bundle built: $bundle. Rebuild UtilitySorcery.dll to embed it."
}
finally {
    foreach($key in $originals.Keys){ [IO.File]::WriteAllBytes($key,$originals[$key]) }
}
