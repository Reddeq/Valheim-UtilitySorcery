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
        const string portalPath = "Assets/AnomalyPressure/HiddenAnomaly.shader";
        var portal = AssetDatabase.LoadAssetAtPath<Shader>(portalPath);
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
        if (!shader || !portal) throw new InvalidOperationException("AnomalyPressure shader is not imported.");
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
                }, new AssetBundleBuild { assetBundleName = "hiddenanomaly", assetNames = new[] { portalPath } }
            }, BuildAssetBundleOptions.StrictMode |
                BuildAssetBundleOptions.ForceRebuildAssetBundle |
                BuildAssetBundleOptions.ChunkBasedCompression,
                BuildTarget.StandaloneWindows64);
            var errors = ShaderUtil.GetShaderMessages(shader).Concat(ShaderUtil.GetShaderMessages(portal))
                .Where(message => message.severity == ShaderCompilerMessageSeverity.Error)
                .ToArray();
            if (!manifest || errors.Length > 0)
                throw new InvalidOperationException("AnomalyPressure shader compile: " +
                    string.Join("; ", errors.Select(e => e.message)));
            if (manifest.GetAllDependencies("anomalypressure").Length != 0 ||
                manifest.GetAllDependencies("hiddenanomaly").Length != 0)
                throw new InvalidOperationException("Anomaly shader bundles must be self-contained.");
            Verify(Path.Combine(output,"anomalypressure"), path, true);
            Verify(Path.Combine(output,"hiddenanomaly"), portalPath, false);
            var target = Path.Combine(root, "assets", "vfx", "anomalypressure");
            File.Copy(Path.Combine(output, "anomalypressure"), target, true);
            File.Copy(Path.Combine(output,"hiddenanomaly"), Path.Combine(root,"assets","vfx","hiddenanomaly"),true);
            Debug.Log("AnomalyPressure and hidden aperture shaders bundled into " + target);
        }
        finally
        {
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, oldApis);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, oldAuto);
        }
    }

    // A successful compiler exit is insufficient: use the same memory-load
    // API as the plugin, then actually draw both bundled shaders.
    private static void Verify(string file,string address,bool pressure)
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
            throw new InvalidOperationException("A graphics device is needed for shader render verification.");
        var bundle=AssetBundle.LoadFromMemory(File.ReadAllBytes(file));
        if(!bundle)throw new InvalidOperationException("Cannot reopen "+file);
        Texture2D tex=null,read=null;
        RenderTexture target=null,previous=RenderTexture.active;
        Material mat=null;
        try
        {
            var shader=bundle.LoadAsset<Shader>(address);
            if(!shader || !shader.isSupported || shader.passCount!=1)
                throw new InvalidOperationException("Unsupported bundled shader: "+address);
            mat=new Material(shader);
            tex=new Texture2D(128,96,TextureFormat.RGBA32,false,true);
            var pixels=new Color32[128*96];
            for(int y=0;y<96;y++)for(int x=0;x<128;x++)
                pixels[y*128+x]=new Color32((byte)(x*2),(byte)(y*2),(byte)(((x/8+y/8)%2)*255),255);
            tex.SetPixels32(pixels);tex.Apply();
            target=new RenderTexture(128,96,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            target.Create();
            read=new Texture2D(128,96,TextureFormat.RGBA32,false,true);
            if(pressure){mat.SetFloat("_HiddenCuts",1f);mat.SetFloat("_Wave",1f);mat.SetFloat("_Chromatic",0f);mat.SetFloat("_Pressure",0f);}
            Graphics.Blit(tex,target,mat,0);
            RenderTexture.active=target;read.ReadPixels(new Rect(0,0,128,96),0,0);read.Apply();
            var before=read.GetPixels32();
            if(before.Max(v=>v.r)-before.Min(v=>v.r)<100)
                throw new InvalidOperationException("Shader drew no recognizable source image: "+address);
            if(pressure)
            {
                mat.SetFloat("_Pressure",1f);
                Graphics.Blit(tex,target,mat,0);
                RenderTexture.active=target;read.ReadPixels(new Rect(0,0,128,96),0,0);read.Apply();
                var after=read.GetPixels32();
                int changed=Enumerable.Range(0,after.Length).Count(i=>Math.Abs(after[i].b-before[i].b)>40);
                if(changed<100)throw new InvalidOperationException("No screen fragments moved.");
                Debug.Log("Hidden cuts render verified: "+changed+" changed pixels.");
            }
            Debug.Log("Anomaly bundle memory load and image verified: "+address);
        }
        finally
        {
            RenderTexture.active=previous;
            if(mat)UnityEngine.Object.DestroyImmediate(mat);
            if(read)UnityEngine.Object.DestroyImmediate(read);
            if(tex)UnityEngine.Object.DestroyImmediate(tex);
            if(target){target.Release();UnityEngine.Object.DestroyImmediate(target);}
            bundle.Unload(true);
        }
    }}
