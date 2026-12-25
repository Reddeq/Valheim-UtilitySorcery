using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

// Produces a real runtime shader: ShaderLab text alone cannot be compiled
// inside a Valheim/BepInEx player. Embed this bundle into UtilitySorcery.dll.
public static class AnomalyPressureBuild
{
    public static void Build()
    {
        const string path = "Assets/AnomalyPressure/AnomalyPressure.shader";
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
        if (!shader) throw new InvalidOperationException("AnomalyPressure shader is not imported.");
        var root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var output = Path.Combine(root, ".tools", "AnomalyPressureBundle");
        Directory.CreateDirectory(output);
        var oldApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64);
        var oldAuto = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64);
        try
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan });
            var manifest = BuildPipeline.BuildAssetBundles(output, new[] {
                new AssetBundleBuild {
                    assetBundleName = "anomalypressure",
                    assetNames = new[] { path }
                }
            }, BuildAssetBundleOptions.StrictMode |
                BuildAssetBundleOptions.ForceRebuildAssetBundle |
                BuildAssetBundleOptions.ChunkBasedCompression,
                BuildTarget.StandaloneWindows64);
            var errors = ShaderUtil.GetShaderMessages(shader)
                .Where(message => message.severity == ShaderCompilerMessageSeverity.Error)
                .ToArray();
            if (!manifest || errors.Length > 0)
                throw new InvalidOperationException("AnomalyPressure shader compile: " +
                    string.Join("; ", errors.Select(e => e.message)));
            var target = Path.Combine(root, "assets", "vfx", "anomalypressure");
            File.Copy(Path.Combine(output, "anomalypressure"), target, true);
            Debug.Log("AnomalyPressure shader bundled into " + target);
        }
        finally
        {
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, oldApis);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, oldAuto);
        }
    }
}
