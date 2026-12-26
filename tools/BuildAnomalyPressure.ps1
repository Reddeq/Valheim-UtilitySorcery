param([Parameter(Mandatory=$true)][string]$UnityEditor,
    [ValidateSet('d3d11','vulkan')][string]$GraphicsApi='d3d11')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$source=Join-Path $root 'unity/Reddeq-UtilitySorceryAssets'
$workspace=Join-Path $root '.tools/AnomalyPressureUnity'
$project=Join-Path $workspace 'unity/Reddeq-UtilitySorceryAssets'
$log=Join-Path $workspace "anomaly-$GraphicsApi.log"
foreach($dir in @('Assets/AnomalyPressure','Assets/Editor','ProjectSettings','Packages')){
    [IO.Directory]::CreateDirectory((Join-Path $project $dir))|Out-Null
}
[IO.Directory]::CreateDirectory((Join-Path $workspace 'assets/vfx'))|Out-Null
foreach($file in @('Assets/AnomalyPressure/AnomalyPressure.shader','Assets/AnomalyPressure/AnomalyPressure.shader.meta',
    'Assets/AnomalyPressure/HiddenAnomaly.shader','Assets/AnomalyPressure/HiddenAnomaly.shader.meta',
    'Assets/Editor/AnomalyPressureBuild.cs','Assets/Editor/AnomalyPressureBuild.cs.meta',
    'ProjectSettings/ProjectVersion.txt')){
    Copy-Item -LiteralPath (Join-Path $source $file) -Destination (Join-Path $project $file)
}
# Retain the AssetBundle module. Without it Unity can emit incompatible
# serialized archives even though BuildAssetBundles returns a manifest.
[IO.File]::WriteAllText((Join-Path $project 'Packages/manifest.json'),'{"dependencies":{"com.unity.modules.assetbundle":"1.0.0"}}')
$settings=[IO.File]::ReadAllText((Join-Path $source 'ProjectSettings/ProjectSettings.asset'))
$settings=$settings -replace '(?m)^(  m_ActiveColorSpace: )[01]','${1}1'
[IO.File]::WriteAllText((Join-Path $project 'ProjectSettings/ProjectSettings.asset'),$settings)
$args='-batchmode -quit -force-{0} -projectPath "{1}" -executeMethod AnomalyPressureBuild.Build -logFile "{2}"' -f $GraphicsApi,$project,$log
$process=Start-Process -FilePath $UnityEditor -ArgumentList $args -WindowStyle Hidden -PassThru
$process.WaitForExit()
if($process.ExitCode -ne 0 -or !(Select-String -Path $log -SimpleMatch 'Hidden cuts render verified' -Quiet) -or
    (Select-String -Path $log -SimpleMatch 'AssetBundle is disabled' -Quiet)){
    throw "Shader build or image verification failed ($($process.ExitCode)): $log"
}
foreach($name in @('anomalypressure','hiddenanomaly')){
    Copy-Item -LiteralPath (Join-Path $workspace "assets/vfx/$name") -Destination (Join-Path $root "assets/vfx/$name")
}
Select-String -Path $log -Pattern 'render verified|memory load and image verified'|ForEach-Object {$_.Line}
Write-Output 'Both anomaly bundles verified; rebuild UtilitySorcery.dll to embed them.'
