param(
    [Parameter(Mandatory=$true)][string]$UnityEditor,
    [string]$Workspace,
    [ValidateSet('d3d11','vulkan')][string]$GraphicsApi = 'd3d11',
    [switch]$VerifyOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$Workspace) { $Workspace = Join-Path $root '.tools/CatsEyeUnity' }
$project = [IO.Path]::GetFullPath($Workspace)
$source = Join-Path $root 'unity/Reddeq-UtilitySorceryAssets'
$log = Join-Path $project "catseye-$GraphicsApi.log"
foreach ($folder in @('Assets/Editor','ProjectSettings','Packages')) {
    [IO.Directory]::CreateDirectory((Join-Path $project $folder)) | Out-Null
}
if (!$VerifyOnly) {
    foreach ($file in @('Assets/CatsEye.shader','Assets/CatsEye.shader.meta','Assets/Editor/CatsEyeBuild.cs','Assets/Editor/CatsEyeBuild.cs.meta','Assets/Editor/CatsEyeRender.cs','Assets/Editor/CatsEyeRender.cs.meta','ProjectSettings/ProjectVersion.txt')) {
        Copy-Item -LiteralPath (Join-Path $source $file) -Destination (Join-Path $project $file)
    }
    # Match the installed Valheim player's linear rendering, not the asset project's gamma default.
    $settings = [IO.File]::ReadAllText((Join-Path $source 'ProjectSettings/ProjectSettings.asset'))
    $settings = $settings -replace '(?m)^(  m_ActiveColorSpace: )[01]', '${1}1'
    [IO.File]::WriteAllText((Join-Path $project 'ProjectSettings/ProjectSettings.asset'), $settings)
    [IO.File]::WriteAllText((Join-Path $project 'Packages/manifest.json'), '{"dependencies":{"com.unity.modules.assetbundle":"1.0.0"}}')
}
Copy-Item -LiteralPath (Join-Path $root 'src/Effects/CatsEyeWeatherFog.cs') -Destination (Join-Path $project 'Assets/CatsEyeWeatherFog.cs')
Copy-Item -LiteralPath (Join-Path $root 'tools/CheckCatsEyeFog.cs') -Destination (Join-Path $project 'Assets/Editor/CheckCatsEyeFog.cs')
$method = if ($VerifyOnly) { 'CheckCatsEyeFog.Verify' } else { 'CheckCatsEyeFog.Build' }
$args = '-batchmode -quit -force-{0} -projectPath "{1}" -executeMethod {2} -logFile "{3}"' -f $GraphicsApi,$project,$method,$log
$process = Start-Process -FilePath $UnityEditor -ArgumentList $args -WindowStyle Hidden -PassThru
$process.WaitForExit()
if ($process.ExitCode -ne 0 -or !(Select-String -LiteralPath $log -Quiet -SimpleMatch "Cat's Eye bundle and render checks passed")) {
    throw "Cat's Eye shader build or render check failed ($($process.ExitCode)): $log"
}
Select-String -LiteralPath $log -SimpleMatch "Cat's Eye" | ForEach-Object { $_.Line }
if (!$VerifyOnly) {
    $target = Join-Path $root 'assets/vfx/catseye'
    Copy-Item -LiteralPath (Join-Path $project 'Output/catseye') -Destination $target
    Write-Output "Built: $target"
}
