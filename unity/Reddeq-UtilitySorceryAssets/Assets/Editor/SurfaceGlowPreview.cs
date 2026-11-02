using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// GPU smoke test for the actual packaged shader, independent of a running game.
public static class SurfaceGlowPreview
{
    public static void Verify()
    {
        var root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var output = Path.Combine(root, ".tools", "SurfaceGlowPreview");
        Directory.CreateDirectory(output);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var bundle = AssetBundle.LoadFromFile(Path.Combine(root, "assets/vfx/surfaceglow"));
        if (!bundle) throw new InvalidOperationException("Packaged Surface Glow bundle could not be loaded.");
        var shader = bundle.LoadAsset<Shader>("Assets/SurfaceGlow/SurfaceGlow.shader");
        if (!shader || !shader.isSupported) throw new InvalidOperationException("Packaged shader unsupported on " + SystemInfo.graphicsDeviceType);
        var overlay = new Material(shader);
        var surface = new Material(Shader.Find("Unlit/Color")) { color = new Color(0.35f, 0.25f, 0.16f) };
        var target = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        UnityEngine.Object.DestroyImmediate(target.GetComponent<Collider>());
        target.GetComponent<Renderer>().sharedMaterial = surface;
        target.transform.localScale = Vector3.one * 2;
        var camera = new GameObject("SurfaceGlow Camera").AddComponent<Camera>();
        camera.transform.position = new Vector3(0, 0, -5);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.05f, 0.05f, 0.05f);
        camera.orthographic = true; camera.orthographicSize = 1.5f;
        camera.targetTexture = new RenderTexture(256, 256, 24);
        var mesh = target.GetComponent<MeshFilter>().sharedMesh;
        var properties = new MaterialPropertyBlock();
        properties.SetFloat("_Pulse", 0);
        properties.SetFloat("_Intensity", 0.8f);

        // Exercise the shipped renderer too, without constructing gameplay/world services.
        var mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "UtilitySorcery");
        var entryType = mod.GetType("ReddeqsUtilitySorcery.Effects.SurfaceGlowSystem+Entry", true);
        var entry = Activator.CreateInstance(entryType, BindingFlags.Instance | BindingFlags.NonPublic,
            null, new object[] { target }, null);
        var life = entryType.GetField("Life", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(entry);
        life.GetType().GetMethod("Flash", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(life, new object[] { Time.unscaledTime });
        var configType = mod.GetType("ReddeqsUtilitySorcery.Effects.SorceryEffectConfig", true);
        var fileType = configType.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single().GetParameters()[0].ParameterType;
        // The editor has no BepInEx bootstrap. Keep its real configuration API
        // inside the ignored preview directory, away from the game/profile settings.
        var pathsType = fileType.Assembly.GetType("BepInEx.Paths", true);
        pathsType.GetProperty("ConfigPath").SetValue(null, output);
        pathsType.GetProperty("BepInExConfigPath").SetValue(null, Path.Combine(output, "BepInEx.cfg"));
        var configFile = Activator.CreateInstance(fileType, new object[] { Path.Combine(output, "preview.cfg"), false, null });
        fileType.GetProperty("SaveOnConfigSet").SetValue(configFile, false);
        var config = Activator.CreateInstance(configType, BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { configFile }, null);
        void Setting(string field, float value)
        {
            var setting = configType.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(config);
            setting.GetType().GetProperty("Value").SetValue(setting, value);
        }
        Setting("ObjectOverlayPulse", 0);
        var draw = entryType.GetMethod("Draw", BindingFlags.Instance | BindingFlags.NonPublic);

        Color32[] Render(string name, float opacity, bool shippedRenderer = false)
        {
            properties.SetFloat("_Opacity", opacity);
            Setting("ObjectOverlayOpacity", opacity);
            Camera.CameraCallback submit = current =>
            {
                if (current != camera || opacity <= 0) return;
                if (shippedRenderer) draw.Invoke(entry, new[] { overlay, config, camera });
                else Graphics.DrawMesh(mesh, target.transform.localToWorldMatrix, overlay, 0, camera, 0,
                        properties, ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
            };
            Camera.onPreCull += submit;
            try { camera.Render(); }
            finally { Camera.onPreCull -= submit; }
            RenderTexture.active = camera.targetTexture;
            var pixels = new Texture2D(256, 256, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); pixels.Apply();
            var result = pixels.GetPixels32();
            File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(pixels);
            RenderTexture.active = null;
            return result;
        }
        int Difference(Color32[] a, Color32[] b)
        {
            var total = 0;
            for (var i = 0; i < a.Length; i++)
                total += Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
            return total;
        }
        var baseline = Render("baseline", 0);
        var glow = Render("glow", 0.16f);
        if (Difference(baseline, glow) < 1000) throw new InvalidOperationException("Surface Glow produced no visible mesh pass.");
        var stronger = Render("opacity", 0.32f);
        if (Difference(baseline, stronger) <= Difference(baseline, glow))
            throw new InvalidOperationException("Opacity did not independently increase surface coverage.");

        var center = new Vector3(8000, 10, -8000);
        camera.transform.position = center + new Vector3(0, 0, -5);
        target.transform.localScale = new Vector3(0.6f, 0.7f, 2.4f);
        for (var frame = 0; frame < 8; frame++)
        {
            // Change the pose after the last rendered frame, as with late/interpolated motion.
            target.transform.SetPositionAndRotation(center + new Vector3(Mathf.Sin(frame) * 0.2f, 0, 0),
                Quaternion.Euler(frame * 17, frame * 31, frame * 11));
            var actual = Render("moving-" + frame, 0.16f, true);
            var expected = Render("moving-reference-" + frame, 0.16f);
            if (Difference(actual, expected) > 1000)
                throw new InvalidOperationException("Shipped overlay diverged from the current moving/rotating mesh pose at frame " + frame);
        }
        target.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        target.transform.localScale = Vector3.one * 2;
        camera.transform.position = new Vector3(0, 0, -5);
        camera.orthographic = false;
        camera.ResetProjectionMatrix();
        var stableProjection = camera.projectionMatrix;
        var jitterSamples = new[] { new Vector2(-0.4f, 0.3f), new Vector2(0.35f, -0.45f),
            new Vector2(0.1f, 0.4f), new Vector2(-0.25f, -0.15f) };
        foreach (var path in new[] { RenderingPath.Forward, RenderingPath.DeferredShading })
        {
            camera.renderingPath = path;
            for (var sample = 0; sample < jitterSamples.Length; sample++)
            {
                // Valheim's native TaaComponent deliberately leaves transparency unjittered.
                // Compare the stationary shell against the same projection as the opaque source.
                var jittered = stableProjection;
                jittered.m02 += jitterSamples[sample].x * 2 / 256;
                jittered.m12 += jitterSamples[sample].y * 2 / 256;
                camera.nonJitteredProjectionMatrix = stableProjection;
                camera.projectionMatrix = jittered;
                camera.useJitteredProjectionMatrixForTransparentRendering = false;
                var actual = Render("taa-still-" + path + "-" + sample, 0.16f, true);
                camera.useJitteredProjectionMatrixForTransparentRendering = true;
                var expected = Render("taa-reference-" + path + "-" + sample, 0.16f, true);
                var difference = Difference(actual, expected);
                Debug.Log("Surface Glow stationary TAA projection difference " + path + " " + sample + ": " + difference);
                if (difference > 16)
                    throw new InvalidOperationException("Stationary Surface Glow uses a different projection from opaque geometry under TAA: " + difference);
            }
        }
        camera.renderingPath = RenderingPath.Forward;
        camera.useJitteredProjectionMatrixForTransparentRendering = false;
        camera.orthographic = true;
        camera.ResetProjectionMatrix();
        var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(obstacle.GetComponent<Collider>());
        obstacle.transform.position = new Vector3(0, 0, -2);
        obstacle.transform.localScale = new Vector3(3, 3, 0.2f);
        obstacle.GetComponent<Renderer>().sharedMaterial = surface;
        var hiddenBaseline = Render("occluded-baseline", 0);
        var hiddenGlow = Render("occluded-glow", 0.16f);
        if (Difference(hiddenBaseline, hiddenGlow) != 0)
            throw new InvalidOperationException("Surface Glow is visible through an opaque obstacle.");
        ((IDisposable)entry).Dispose();
        camera.targetTexture.Release();
        UnityEngine.Object.DestroyImmediate(camera.targetTexture);
        UnityEngine.Object.DestroyImmediate(overlay);
        UnityEngine.Object.DestroyImmediate(surface);
        bundle.Unload(true);
        Debug.Log("Surface Glow GPU checks passed: packaged shader, visible transparent mesh pass, independent opacity, 8 moving/rotating shipped-renderer poses at world 8000, 4 stationary TAA projections in Forward and Deferred, opaque obstacle occlusion. " + SystemInfo.graphicsDeviceType);
    }
}
