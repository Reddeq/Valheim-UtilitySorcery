using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class DreamArenaGroundBuild
{
    private const string ShaderPath = "Assets/DreamArena/DreamArenaGround.shader";
    private static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
    public static void Build()
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        if (!shader) throw new InvalidOperationException("Arena ground shader missing.");
        var output = Path.Combine(Root, ".tools", "DreamArenaGroundBundle"); Directory.CreateDirectory(output);
        var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64);
        var automatic = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64);
        try
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan });
            var result = BuildPipeline.BuildAssetBundles(output, new[] { new AssetBundleBuild {
                assetBundleName = "ground", assetNames = new[] { ShaderPath }
            } }, BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.ForceRebuildAssetBundle | BuildAssetBundleOptions.ChunkBasedCompression,
                BuildTarget.StandaloneWindows64);
            var errors = ShaderUtil.GetShaderMessages(shader).Where(m => m.severity == ShaderCompilerMessageSeverity.Error).ToArray();
            if (!result || errors.Length != 0) throw new InvalidOperationException("Arena shader compilation failed: " + string.Join("; ", errors.Select(e => e.message)));
            File.Copy(Path.Combine(output, "ground"), Path.Combine(Root, "assets", "dreams", "ground"), true);
            Debug.Log("Dream arena ground bundle built for D3D11/Vulkan.");
        }
        finally
        {
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, apis);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, automatic);
        }
    }
    public static void Verify()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var bundle = AssetBundle.LoadFromFile(Path.Combine(Root, "assets", "dreams", "ground"));
        var shader = bundle ? bundle.LoadAsset<Shader>(ShaderPath) : null;
        if (!shader || !shader.isSupported) throw new InvalidOperationException("Packaged arena shader unsupported.");
        var material = new Material(shader);
        Texture2D Solid(Color color)
        { var t = new Texture2D(2, 2); t.SetPixels(new[] { color, color, color, color }); t.Apply(); return t; }
        // Deliberately zero alpha: terrain textures must never punch holes in the mesh.
        material.SetTexture("_GrassTex", Solid(new Color(.15f, .5f, .18f, 0)));
        material.SetTexture("_DirtTex", Solid(new Color(.5f, .25f, .08f, 0)));
        material.SetTexture("_RockTex", Solid(new Color(.3f, .32f, .34f, 0)));
        var mesh = new Mesh { vertices = new[] { new Vector3(-8, 0, -8), new Vector3(8, 0, -8), new Vector3(-8, 0, 8), new Vector3(8, 0, 8) },
            triangles = new[] { 0, 2, 1, 1, 2, 3 }, uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one },
            colors = new[] { Color.red, Color.green, Color.red, Color.green } };
        mesh.RecalculateNormals(); mesh.RecalculateTangents();
        var ground = new GameObject("Arena shader test surface"); ground.AddComponent<MeshFilter>().sharedMesh = mesh; ground.AddComponent<MeshRenderer>().sharedMaterial = material;
        var light = new GameObject("Arena preview sun").AddComponent<Light>(); light.type = LightType.Directional; light.transform.rotation = Quaternion.Euler(70, 20, 0); light.intensity = .8f;
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.37f, .43f, .47f);
        var camera = new GameObject("Arena preview camera").AddComponent<Camera>();
        camera.transform.position = new Vector3(0, 10, 0); camera.transform.rotation = Quaternion.Euler(90, 0, 0);
        camera.orthographic = true; camera.orthographicSize = 8; camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.magenta; camera.targetTexture = new RenderTexture(256, 256, 24);
        var trace = new System.Collections.Generic.List<string>();
        DreamArenaCameraProbe.Trace = trace.Add;
        var probe = camera.gameObject.AddComponent<DreamArenaCameraProbe>();
        Camera.CameraCallback pre = c => { if (c == camera) trace.Add("global.PreCull"); };
        Camera.CameraCallback post = c => { if (c == camera) trace.Add("global.PostRender"); };
        Camera.onPreCull += pre; Camera.onPostRender += post;
        try { camera.Render(); Debug.Log("Arena Unity callback order: " + string.Join(" -> ", trace)); }
        finally { Camera.onPreCull -= pre; Camera.onPostRender -= post; DreamArenaCameraProbe.Trace = null; UnityEngine.Object.DestroyImmediate(probe); }
        camera.orthographic = false; camera.farClipPlane = 2000;
        var jittered = Matrix4x4.Perspective(60, 1, camera.nearClipPlane, camera.farClipPlane); jittered.m02 += .001f;
        camera.projectionMatrix = jittered; camera.farClipPlane = 180;
        Debug.Log("Arena projection diagnostic: farClip=" + camera.farClipPlane + " manually_set_projection_preserved=" + camera.projectionMatrix.Equals(jittered));
        camera.ResetProjectionMatrix(); camera.farClipPlane = 1000; camera.orthographic = true;
        var pixels = new Texture2D(256, 256, TextureFormat.RGB24, false);
        var output = Path.Combine(Root, ".tools", "DreamArenaGroundPreview"); Directory.CreateDirectory(output);
        foreach (var path in new[] { RenderingPath.Forward, RenderingPath.DeferredShading })
        {
            // Orthographic cameras fall back to Forward in Unity's built-in pipeline.
            camera.orthographic = path == RenderingPath.Forward;
            camera.fieldOfView = 2 * Mathf.Atan(.8f) * Mathf.Rad2Deg;
            camera.renderingPath = path;
            RenderSettings.fog = path == RenderingPath.Forward; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = .035f;
            RenderSettings.fogColor = new Color(.53f, .61f, .65f);
            Color32[] previous = null;
            for (int frame = 0; frame < 4; frame++)
            {
                camera.Render();
                if (camera.actualRenderingPath != path) throw new InvalidOperationException("Requested render path fell back to " + camera.actualRenderingPath);
                RenderTexture.active = camera.targetTexture;
                pixels.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); pixels.Apply(); RenderTexture.active = null;
                var data = pixels.GetPixels32();
                for (int y = 8; y < 248; y++) for (int x = 8; x < 248; x++)
                {
                    var p = data[y * 256 + x];
                    if (p.r > 200 && p.b > 200 && p.g < 50) throw new InvalidOperationException("Transparent ground hole at " + x + "/" + y);
                    if (previous != null && !p.Equals(previous[y * 256 + x])) throw new InvalidOperationException("Unstable ground pixels across identical renders.");
                }
                previous = data;
            }
            var left = pixels.GetPixel(32, 128); var right = pixels.GetPixel(224, 128);
            if (Vector3.Distance(new Vector3(left.r, left.g, left.b), new Vector3(right.r, right.g, right.b)) < .05f)
                throw new InvalidOperationException("Ground vertex weights did not blend textures.");
            for (int x = 16; x < 240; x++)
            {
                Color a = pixels.GetPixel(x, 128), b = pixels.GetPixel(x + 1, 128);
                if (Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)) > .04f)
                    throw new InvalidOperationException("Visible material seam in ground blend.");
            }
            File.WriteAllBytes(Path.Combine(output, path + ".png"), pixels.EncodeToPNG());
            Debug.Log("Arena GPU check passed: " + path + "; opaque alpha=0 textures; smooth blend; four stable frames.");
        }
        bundle.Unload(false);
    }
    public static void VerifyTerrainTextures()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var directory = Path.Combine(Root, ".tools", "DreamArenaGroundPreview", "NativeTextures");
        var array = new Texture2DArray(256, 256, 16, TextureFormat.RGBA32, false, false)
        { name = "terrain_d_array preview", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
        for (int layer = 0; layer < 16; layer++)
        {
            var image = new Texture2D(2, 2);
            if (!image.LoadImage(File.ReadAllBytes(Path.Combine(directory, "layer-" + layer + ".png"))))
                throw new InvalidOperationException("Run AuditDreamArenaTerrainTextures.py before the native texture preview.");
            if (image.width != 256 || image.height != 256) throw new InvalidOperationException("Unexpected native terrain texture size.");
            array.SetPixels(image.GetPixels(), layer); UnityEngine.Object.DestroyImmediate(image);
        }
        array.Apply(false, false);
        var bundle = AssetBundle.LoadFromFile(Path.Combine(Root, "assets", "dreams", "ground"));
        var shader = bundle ? bundle.LoadAsset<Shader>(ShaderPath) : null;
        if (!shader || !shader.isSupported) throw new InvalidOperationException("Packaged ground shader unavailable.");
        var material = new Material(shader); material.SetTexture("_TerrainArray", array);
        material.SetVector("_TerrainLayers", new Vector4(0, 3, 4, 0)); material.EnableKeyword("ARENA_TERRAIN_ARRAY");
        var vertices = new System.Collections.Generic.List<Vector3>(); var uv = new System.Collections.Generic.List<Vector2>();
        var colors = new System.Collections.Generic.List<Color>(); var triangles = new System.Collections.Generic.List<int>();
        for (int z = 0; z <= 32; z++) for (int x = 0; x <= 32; x++)
        {
            vertices.Add(new Vector3(x - 16, Mathf.Sin(x * .15f) * Mathf.Cos(z * .12f) * .4f, z - 16));
            uv.Add(new Vector2(x * .25f, z * .25f));
            float t = x / 16f, grass = Mathf.Max(1 - t, 0), rock = Mathf.Max(t - 1, 0);
            colors.Add(new Color(grass, 1 - grass - rock, rock, 1));
            if (x == 32 || z == 32) continue;
            int a = z * 33 + x; triangles.AddRange(new[] { a, a + 33, a + 1, a + 1, a + 33, a + 34 });
        }
        var mesh = new Mesh(); mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetColors(colors); mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals(); mesh.RecalculateTangents();
        var ground = new GameObject("Actual terrain albedo preview"); ground.AddComponent<MeshFilter>().sharedMesh = mesh; ground.AddComponent<MeshRenderer>().sharedMaterial = material;
        // Neutral light isolates albedo selection from the game's cold fog/color grading.
        var sun = new GameObject("Native albedo verification light").AddComponent<Light>(); sun.type = LightType.Directional;
        sun.transform.rotation = Quaternion.Euler(55, 30, 0); sun.color = Color.white; sun.intensity = .9f;
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.gray; RenderSettings.fog = false;
        var camera = new GameObject("Native terrain preview camera").AddComponent<Camera>(); camera.renderingPath = RenderingPath.DeferredShading;
        camera.transform.position = new Vector3(0, 24, -27); camera.transform.LookAt(Vector3.zero);
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.39f, .47f, .54f);
        camera.targetTexture = new RenderTexture(1024, 768, 24); camera.Render();
        if (camera.actualRenderingPath != RenderingPath.DeferredShading) throw new InvalidOperationException("Deferred preview fell back.");
        RenderTexture.active = camera.targetTexture; var output = new Texture2D(1024, 768, TextureFormat.RGB24, false);
        output.ReadPixels(new Rect(0, 0, 1024, 768), 0, 0); output.Apply(); RenderTexture.active = null;
        int greenPixels = 0, earthPixels = 0;
        foreach (var pixel in output.GetPixels32())
        {
            if (pixel.g > pixel.r + 8 && pixel.g > pixel.b + 8) greenPixels++;
            if (pixel.r > pixel.b + 8 && pixel.g > pixel.b + 4) earthPixels++;
        }
        File.WriteAllBytes(Path.Combine(Root, ".tools", "DreamArenaGroundPreview", "NativeTerrain.png"), output.EncodeToPNG());
        if (greenPixels < 1024 || earthPixels < 1024) throw new InvalidOperationException("Native grass/earth layers were not rendered; grass=" + greenPixels + " earth=" + earthPixels);
        Debug.Log("Arena native texture GPU preview passed: terrain_d_array layers 0/3/4, eight repeats over 32 m, actual Deferred; grass_pixels=" + greenPixels + " earth_pixels=" + earthPixels);
        bundle.Unload(false);
    }
}
