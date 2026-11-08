using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class DreamWakeTotemBuild
{
    private const string Folder = "Assets/DreamWakeTotem";
    private const string PrefabPath = Folder + "/DreamWakeTotem.prefab";
    public static void Build()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(Folder + "/InceptionTotem.fbx");
        importer.importAnimation = false; importer.importCameras = false; importer.importLights = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.SaveAndReimport();
        foreach (string name in new[] { "Albedo", "MetallicSmoothness", "Normal" })
        {
            var texture = (TextureImporter)AssetImporter.GetAtPath(Folder + "/" + name + ".png");
            texture.textureType = name == "Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
            texture.sRGBTexture = name == "Albedo"; texture.maxTextureSize = 512;
            texture.mipmapEnabled = true; texture.textureCompression = TextureImporterCompression.Compressed;
            texture.SaveAndReimport();
        }
        var shader = Shader.Find("Standard");
        if (!shader) throw new InvalidOperationException("Built-in Standard shader unavailable.");
        var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Totem.mat");
        if (!material) { material = new Material(shader); AssetDatabase.CreateAsset(material, Folder + "/Totem.mat"); }
        material.shader = shader;
        material.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Albedo.png"));
        material.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/MetallicSmoothness.png"));
        material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Normal.png"));
        material.SetFloat("_GlossMapScale", .65f);
        material.EnableKeyword("_METALLICGLOSSMAP"); material.EnableKeyword("_NORMALMAP");
        // Small albedo emission preserves the silhouette in unlit crypts; normal
        // lighting and the existing green marker light still shade the surface.
        material.SetTexture("_EmissionMap", material.GetTexture("_MainTex"));
        material.SetColor("_EmissionColor", new Color(.12f, .12f, .12f)); material.EnableKeyword("_EMISSION");
        EditorUtility.SetDirty(material);
        var root = new GameObject("DreamWakeTotem");
        try
        {
            var model = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/InceptionTotem.fbx"), root.transform);
            model.name = "Model";
            var renderers = model.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0) throw new InvalidOperationException("Imported totem has no mesh renderers.");
            foreach (var renderer in renderers) renderer.sharedMaterials = renderer.sharedMaterials.Select(_ => material).ToArray();
            var bounds = renderers[0].bounds; foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            Debug.Log("[WakeTotem] Original bounds=" + bounds.ToString("F5"));
            model.transform.localScale *= .22f / bounds.size.y;
            bounds = renderers[0].bounds; foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            model.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
        AssetDatabase.SaveAssets();
        VerifyPrefab();
        var repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var output = Path.Combine(repo, ".tools/WakeTotemBundle"); Directory.CreateDirectory(output);
        var previousApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64);
        bool previousDefault = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64);
        try
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan });
            var manifest = BuildPipeline.BuildAssetBundles(output, new[] {
                new AssetBundleBuild { assetBundleName = "waketotem", assetNames = new[] { PrefabPath } }
            }, BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.ForceRebuildAssetBundle
                | BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
            if (!manifest) throw new InvalidOperationException("Wake totem bundle build failed.");
            File.Copy(Path.Combine(output, "waketotem"), Path.Combine(repo, "assets/dreams/waketotem"), true);
        }
        finally
        {
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, previousApis);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, previousDefault);
        }
    }
    private static void VerifyPrefab()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        foreach (var component in prefab.GetComponentsInChildren<Component>(true))
            if (!(component is Transform) && !(component is MeshFilter) && !(component is MeshRenderer))
                throw new InvalidOperationException("Unexpected totem component: " + component.GetType());
        int triangles = prefab.GetComponentsInChildren<MeshFilter>().Sum(m => m.sharedMesh.triangles.Length / 3);
        if (triangles != 432) throw new InvalidOperationException("Expected the 432-triangle Low Poly model, got " + triangles);
        Debug.Log("[WakeTotem] Verified mesh-only Low Poly prefab, triangles=" + triangles);
    }
    public static void Verify()
    {
        VerifyPrefab();
        var repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var bundle = AssetBundle.LoadFromFile(Path.Combine(repo, "assets/dreams/waketotem"));
        if (!bundle) throw new InvalidOperationException("Built bundle could not load.");
        GameObject instance = null;
        try
        {
            instance = UnityEngine.Object.Instantiate(bundle.LoadAsset<GameObject>(PrefabPath));
            var renderers = instance.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds; foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            if (Mathf.Abs(bounds.min.y) > .0001f || Mathf.Abs(bounds.size.y - .22f) > .0001f
                || Mathf.Abs(bounds.center.x) > .0001f || Mathf.Abs(bounds.center.z) > .0001f)
                throw new InvalidOperationException("Totem pivot/scale invalid: " + bounds);
            var cameraObject = new GameObject("Preview camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.transform.position = new Vector3(.38f, .25f, -.45f); camera.transform.LookAt(new Vector3(0,.1f,0));
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.025f,.03f,.035f);
            var lightObject = new GameObject("Crypt marker light"); var light = lightObject.AddComponent<Light>();
            light.type = LightType.Point; light.transform.position = new Vector3(.15f,.35f,-.2f); light.range = 1.4f; light.intensity = .45f;
            RenderSettings.ambientLight = new Color(.03f,.03f,.03f);
            var target = new RenderTexture(512,512,24); camera.targetTexture = target;
            var pixels = new Texture2D(512,512,TextureFormat.RGB24,false);
            for (int frame = 0; frame < 2; frame++)
            {
                instance.transform.localRotation = Quaternion.Euler(0,frame * 137,0);
                camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0,0,512,512),0,0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(repo, ".tools/waketotem-preview-" + frame + ".png"), pixels.EncodeToPNG());
            }
            RenderTexture.active = null; camera.targetTexture = null; target.Release();
            UnityEngine.Object.DestroyImmediate(pixels); UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(cameraObject); UnityEngine.Object.DestroyImmediate(lightObject);
            foreach (var renderer in renderers) foreach (var material in renderer.sharedMaterials)
                if (!material.shader || !material.shader.isSupported || ShaderUtil.GetShaderMessages(material.shader).Any(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error))
                    throw new InvalidOperationException("Totem shader unsupported or contains errors.");
            Debug.Log("[WakeTotem] Bundle, material, floor pivot, size and rotated previews verified.");
        }
        finally { if (instance) UnityEngine.Object.DestroyImmediate(instance); bundle.Unload(true); }
    }
}
