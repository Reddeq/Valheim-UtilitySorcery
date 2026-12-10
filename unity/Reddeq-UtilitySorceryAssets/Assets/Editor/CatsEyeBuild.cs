using System;
using System.IO;
using System.Linq;
using ReddeqsUtilitySorcery.Effects;

using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

public static class CatsEyeBuild
{
    private const string Source = "Assets/CatsEye.shader", Address = "catseye", BundleName = "catseye";
    private static string Output => Path.GetFullPath(Path.Combine(Application.dataPath, "../Output"));

    public static void Build()
    {
        Require(PlayerSettings.colorSpace == ColorSpace.Linear, "use the same linear color space as Valheim");
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Source);
        Require(shader, "production shader is missing");
        Directory.CreateDirectory(Output);
        var target = BuildTarget.StandaloneWindows64;
        var oldAuto = PlayerSettings.GetUseDefaultGraphicsAPIs(target);
        var oldApis = PlayerSettings.GetGraphicsAPIs(target);
        try
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
            PlayerSettings.SetGraphicsAPIs(target, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan });
            var builds = new[] { new AssetBundleBuild {
                assetBundleName = BundleName, assetNames = new[] { Source }, addressableNames = new[] { Address }
            } };
            var manifest = BuildPipeline.BuildAssetBundles(Output, builds, BuildAssetBundleOptions.StrictMode
                | BuildAssetBundleOptions.ForceRebuildAssetBundle | BuildAssetBundleOptions.ChunkBasedCompression, target);
            Require(manifest && manifest.GetAllDependencies(BundleName).Length == 0,
                "bundle must build and have no external dependencies");
            var errors = ShaderUtil.GetShaderMessages(shader).Where(m => m.severity == ShaderCompilerMessageSeverity.Error);
            Require(!errors.Any(), string.Join("; ", errors.Select(e => e.message)));
            Verify();
        }
        finally
        {
            PlayerSettings.SetGraphicsAPIs(target, oldApis);
            PlayerSettings.SetUseDefaultGraphicsAPIs(target, oldAuto);
        }
    }

    public static void Verify()
    {
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "a real graphics device is required");
        Require(QualitySettings.activeColorSpace == ColorSpace.Linear, "run the render fixture in Valheim's linear color space");
        var bundle = AssetBundle.LoadFromMemory(File.ReadAllBytes(Path.Combine(Output, BundleName)));
        Require(bundle, "cannot reopen bundled bytes");
        try
        {
            Require(bundle.GetAllAssetNames().SequenceEqual(new[] { Address }), "unexpected bundle addresses");
            var shader = bundle.LoadAsset<Shader>(Address);
            Require(shader && shader.isSupported && shader.passCount == CatsEyeRender.PassCount, "bundled shader is unsupported");
            CheckImage(shader);
            CheckExperimental(shader);
            Debug.Log("Cat's Eye bundle and render checks passed on " + SystemInfo.graphicsDeviceType + "/" + QualitySettings.activeColorSpace);
        }
        finally { bundle.Unload(true); }
    }

    private static void CheckImage(Shader shader)
    {
        var material = new Material(shader);
        var previous = Target(1, 1, RenderTextureFormat.ARGBHalf);
        var current = Target(1, 1, RenderTextureFormat.ARGBHalf);
        var output = Target(80, 60, RenderTextureFormat.ARGB32);
        var source = new Texture2D(80, 60, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point };
        var depth = new Texture2D(80, 60, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point };
        var formerDepth = Shader.GetGlobalTexture("_CameraDepthTexture");
        var far = SystemInfo.usesReversedZBuffer ? (byte)0 : (byte)255;
        Color32 Depth(bool geometry) => new Color32(geometry ? (byte)128 : far, 0, 0, 255);
        var baseline = Target(80, 60, RenderTextureFormat.ARGB32);
        var original = RenderTexture.active;
        try
        {
            Fill(depth, (x, y) => Depth(true));
            Shader.SetGlobalTexture("_CameraDepthTexture", depth);
            Graphics.Blit(Texture2D.blackTexture, previous);
            Fill(source, (x, y) => x < 24 ? new Color32(220, 220, 220, 255) : new Color32(24, 23, 22, 255));
            Render(source, previous, current, output, material, .016f);
            Graphics.Blit(source, baseline);
            Require(Read(output).SequenceEqual(Read(baseline)), "lit frame (including shadows) must be pixel-identical");

            Fill(source, (x, y) => x < 8 && y < 8 ? new Color32(235, 190, 85, 255)
                : x < 45 ? new Color32(36, 31, 27, 255) : x < 70 ? new Color32(24, 22, 20, 255) : new Color32(0, 0, 0, 255));
            Render(source, current, previous, output, material, .016f);
            var nearlyOff = Read(output);
            for (var frame = 0; frame < 60; ++frame)
            {
                Render(source, previous, current, output, material, .016f);
                (previous, current) = (current, previous);
            }
            var adapted = Read(output);
            Graphics.Blit(source, baseline);
            var unmodified = Read(baseline);
            var dark = 30 + 30 * 80;
            var deeper = 60 + 30 * 80;
            Require(adapted[dark].r > unmodified[dark].r && adapted[deeper].r > unmodified[deeper].r
                && unmodified[dark].r > unmodified[deeper].r && unmodified[deeper].r > 0,
                "dark surfaces must lighten despite a small bright flame");
            Require(adapted[dark].r > adapted[deeper].r && adapted[dark].r > nearlyOff[dark].r,
                "dark detail must survive and the gain must ramp up");
            var highlights = Enumerable.Range(0, adapted.Length).Where(i => unmodified[i].r > 200).ToArray();
            Require(highlights.Length == 64 && highlights.All(i => adapted[i].Equals(unmodified[i]))
                && adapted[79].Equals(unmodified[79]),
                "highlights and black must be unchanged");

            // Look up: sky fills two thirds of the view, but the same ground stays dark.
            Fill(source, (x, y) => y >= 20 ? new Color32(220, 220, 220, 255) : new Color32(36, 31, 27, 255));
            Fill(depth, (x, y) => Depth(y < 20));
            Render(source, previous, current, output, material, .016f);
            var warm = Read(previous)[0].r;
            var withSky = Read(current)[0].r;
            Require(warm > 200 && withSky == warm, "bright sky must not change the meter reading for dark ground");
            (previous, current) = (current, previous);

            // Almost no ground is visible; a single bright object cannot set exposure.
            Fill(depth, (x, y) => Depth(x >= 70 && y >= 50));
            Render(source, previous, current, output, material, .016f);
            var mostlySky = Read(current)[0].r;
            Require(mostlySky == warm, "an almost empty meter must hold the last reliable reading");
            (previous, current) = (current, previous);

            // The same bright pixels now represent real geometry: bright exit, not sky.
            Fill(depth, (x, y) => Depth(true));
            // Repeat brief bright/dark alternations like gaps between leaves while moving.
            for (var burst = 0; burst < 3; ++burst)
            {
                Fill(source, (x, y) => new Color32(220, 220, 220, 255));
                Frame(5);
                Require(Read(previous)[0].r == warm, "a brief bright gap must not change adaptation");
                Fill(source, (x, y) => new Color32(24, 23, 22, 255));
                Frame(2);
            }
            Fill(source, (x, y) => y >= 20 ? new Color32(220, 220, 220, 255) : new Color32(36, 31, 27, 255));
            var firstBrightStep = warm;
            for (var frame = 0; frame < 12 && firstBrightStep == warm; ++frame)
            {
                Frame(1);
                firstBrightStep = Read(previous)[0].r;
            }
            Require(firstBrightStep < warm && firstBrightStep >= warm - 12,
                "a persistent bright exit starts a gradual change, not a cut or an indefinite hold");
            Frame(60);
            Graphics.Blit(source, baseline);
            Require(Read(previous)[0].r == 0 && Read(output).SequenceEqual(Read(baseline)),
                "after adaptation, a lit scene is again pixel-identical");

            // Move bright one-pixel slats across the original 8x6 grid, without changing coverage.
            // An instantaneous 48-point meter saw either entirely bright or entirely dark here.
            var slats = new byte[2];
            for (var phase = 0; phase < slats.Length; ++phase)
            {
                Graphics.Blit(Texture2D.blackTexture, previous);
                Fill(source, (x, y) => x % 10 == 4 + phase
                    ? new Color32(220, 220, 220, 255) : new Color32(24, 23, 22, 255));
                Frame(60);
                slats[phase] = Read(previous)[0].r;
            }
            Require(Math.Abs(slats[0] - slats[1]) <= 26 && slats.All(value => value > 160 && value < 250),
                $"meter must see comparable mixed lighting as slats move: {slats[0]} vs {slats[1]}");
            var wide = new Texture2D(1920, 64, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point };
            try
            {
                int minMeter = 255, maxMeter = 0, minWall = 255, maxWall = 0;
                for (int phase = 0; phase < 10; ++phase)
                {
                    Fill(wide, (x, y) => x < 40 ? new Color32(8, 8, 8, 255) : x % 10 == phase
                        ? new Color32(220, 220, 220, 255) : new Color32(2, 2, 2, 255));
                    for (int frame = 0; frame < (phase == 0 ? 60 : 20); ++frame)
                    {
                        Render(wide, previous, current, output, material, .016f);
                        (previous, current) = (current, previous);
                        if (phase == 0 && frame < 59) continue;
                        int meter = Read(previous)[0].r, wall = Read(output)[0].r;
                        minMeter = Math.Min(meter, minMeter); maxMeter = Math.Max(meter, maxMeter);
                        minWall = Math.Min(wall, minWall); maxWall = Math.Max(wall, maxWall);
                    }
                }
                Debug.Log($"Cat's Eye moving 1920px slats: meter {minMeter}..{maxMeter}; wall {minWall}..{maxWall}; " +
                    $"dark surface {unmodified[dark].r}->{adapted[dark].r}, deep {unmodified[deeper].r}->{adapted[deeper].r}");
                Require(minMeter > 150 && maxMeter < 245 && maxMeter - minMeter <= 4 && maxWall - minWall <= 1,
                    "constant lit area must not pulse the meter or the stationary wall");
                Require(adapted[dark].r <= 2 * unmodified[dark].r + 1 && adapted[deeper].r <= 2 * unmodified[deeper].r + 1,
                    "shadow gain must not exceed two, allowing for byte rounding");
            }
            finally { UnityEngine.Object.DestroyImmediate(wide); }
            Debug.Log($"Cat's Eye shadow red: {unmodified[dark].r} -> {nearlyOff[dark].r} -> {adapted[dark].r}; " +
                $"deeper shadow: {unmodified[deeper].r} -> {adapted[deeper].r}; lit-frame difference: zero; " +
                $"meter: {warm} -> sky {withSky} -> mostly sky {mostlySky} -> exit {firstBrightStep} -> 0; " +
                $"short bursts held at {warm}; moving slats {slats[0]}/{slats[1]}");

            void Frame(int count)
            {
                for (var frame = 0; frame < count; ++frame)
                {
                    Render(source, previous, current, output, material, .016f);
                    (previous, current) = (current, previous);
                }
            }
        }
        finally
        {
            RenderTexture.active = original;
            Shader.SetGlobalTexture("_CameraDepthTexture", formerDepth);
            foreach (var resource in new UnityEngine.Object[] { material, previous, current, output, source, depth, baseline })
                UnityEngine.Object.DestroyImmediate(resource);
        }
    }

    private static void CheckExperimental(Shader shader)
    {
        var material = new Material(shader);
        var previous = Target(1, 1, RenderTextureFormat.ARGBHalf);
        var current = Target(1, 1, RenderTextureFormat.ARGBHalf);
        var output = Target(160, 90, RenderTextureFormat.ARGB32);
        var baseline = Target(160, 90, RenderTextureFormat.ARGB32);
        var cache = new RenderTexture(CatsEyeRender.ExperimentalWidth, CatsEyeRender.ExperimentalHeight, 0,
            RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
        { useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Bilinear };
        var source = new Texture2D(160, 90, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point };
        var depth = new Texture2D(160, 90, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point };
        var formerDepth = Shader.GetGlobalTexture("_CameraDepthTexture");
        var original = RenderTexture.active;
        try
        {
            Require(material.HasProperty("_Experimental"), "rebuild the experimental shader bundle");
            material.SetFloat("_Experimental", 1f);
            material.SetFloat("_DayGain", 1.25f);
            material.SetFloat("_NightGain", 3.5f);
            Require(cache.Create(), "experimental cache allocation");
            Fill(depth, (x,y) => new Color32(128,0,0,255));
            Shader.SetGlobalTexture("_CameraDepthTexture", depth);
            Graphics.Blit(Texture2D.blackTexture, previous);
            Fill(source, (x,y) => x < 80 ? new Color32(220,220,220,255)
                : x < 120 ? new Color32(10,10,10,255) : new Color32(0,0,0,255));
            Graphics.Blit(source, baseline);
            var normal = Read(baseline);
            Frame(60);
            var day = Read(output);
            Require(day[100].r > normal[100].r && day[0].Equals(normal[0]) && day[150].Equals(normal[150]),
                "day shadows are lifted, highlights and black are unchanged");
            Require(Read(previous)[0].r < 20, "bright scene settles near minimum adaptation");

            Fill(source, (x,y) => x < 100 ? new Color32(10,10,10,255) : new Color32(0,0,0,255));
            // Do not refresh on the first frame: the cached bright reading must survive.
            CatsEyeRender.Frame(source, previous, current, output, material, .016f, cache, false);
            Require(Read(current)[0].r < 20, "cached illumination remains stable between samples");
            (previous, current) = (current, previous);
            Frame(90);
            var dark = Read(output);
            Require(Read(previous)[0].r > 220 && dark[0].r > day[100].r && dark[0].r <= 35 && dark[150].r == 0,
                "night gain increases shadow visibility without lifting black");

            // Test the monotonic transfer at maximum configured gain using a linear ramp.
            material.SetFloat("_NightGain", 4f);
            Fill(source, (x,y) => new Color32((byte)x,(byte)x,(byte)x,255));
            Graphics.Blit(Texture2D.whiteTexture, previous);
            CatsEyeRender.Frame(source, previous, current, output, material, 0f, cache, false);
            var ramp = Read(output);
            for (int x = 1; x < 160; ++x)
                Require(ramp[x].r >= ramp[x-1].r, "experimental transfer must be monotonic");
            Require(ramp[0].r == 0 && ramp[159].r == 159, "experimental ramp preserves endpoints");
            Debug.Log("Cat's Eye experimental render checks passed");

            void Frame(int count)
            {
                for (int i = 0; i < count; ++i)
                {
                    CatsEyeRender.Frame(source, previous, current, output, material, .016f, cache, i % 6 == 0);
                    (previous, current) = (current, previous);
                }
            }
        }
        finally
        {
            RenderTexture.active = original;
            Shader.SetGlobalTexture("_CameraDepthTexture", formerDepth);
            foreach (var resource in new UnityEngine.Object[] { material, previous, current, output, baseline, cache, source, depth })
                UnityEngine.Object.DestroyImmediate(resource);
        }
    }

    private static void Render(Texture source, RenderTexture previous, RenderTexture current, RenderTexture output,
        Material material, float dt)
    {
        CatsEyeRender.Frame(source, previous, current, output, material, dt);
    }

    private static RenderTexture Target(int w, int h, RenderTextureFormat format) =>
        new RenderTexture(w, h, 0, format, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };

    private static void Fill(Texture2D texture, Func<int, int, Color32> pixel)
    {
        var colors = new Color32[texture.width * texture.height];
        for (var i = 0; i < colors.Length; ++i) colors[i] = pixel(i % texture.width, i / texture.width);
        texture.SetPixels32(colors);
        texture.Apply(false);
    }

    private static Color32[] Read(RenderTexture target)
    {
        RenderTexture.active = target;
        var texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false, true);
        try
        {
            texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
            return texture.GetPixels32();
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Cat's Eye: " + message);
    }
}
