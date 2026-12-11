using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

// Rebuild with the repository's Unity version. The resulting bundle is embedded in the mod DLL.
public static class ClairvoyanceDepthBuild
{
    public static void Build()
    {
        const string shaderPath = "Assets/ClairvoyanceDepth/ClairvoyanceDepth.shader";
        var root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var output = Path.Combine(root, ".tools", "ClairvoyanceDepthBundle");
        Directory.CreateDirectory(output);
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
        if (!shader) throw new InvalidOperationException("Clairvoyance Depth shader was not imported.");
        var previousApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64);
        var previousDefault = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64);
        try
        {
            // Valheim's Windows built-in renderer; do not inherit the editor machine's API choice.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan });
            var manifest = BuildPipeline.BuildAssetBundles(output, new[] {
                new AssetBundleBuild { assetBundleName = "clairvoyance_depth", assetNames = new[] { shaderPath } }
            }, BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.ForceRebuildAssetBundle
                | BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
            var errors = ShaderUtil.GetShaderMessages(shader).Where(m => m.severity == ShaderCompilerMessageSeverity.Error).ToArray();
            if (!manifest || errors.Length > 0)
                throw new InvalidOperationException("Clairvoyance Depth shader/bundle build failed: " + string.Join("; ", errors.Select(m => m.message)));
            var destination = Path.Combine(root, "assets", "vfx");
            Directory.CreateDirectory(destination);
            File.Copy(Path.Combine(output, "clairvoyance_depth"), Path.Combine(destination, "clairvoyance_depth"), true);
            Debug.Log("Clairvoyance Depth bundle built and copied to assets/vfx/clairvoyance_depth.");
        }
        finally
        {
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, previousApis);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, previousDefault);
        }
    }
}
