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

            // Eased adaptation: slow start, half strength at mid-ramp, near the
            // endpoint by the last quarter. A linear step fails the quarter checks.
            Fill(depth, (x, y) => Depth(true));
            Graphics.Blit(Texture2D.blackTexture, previous);
            Fill(source, (x, y) => new Color32(24, 23, 22, 255));
            var rise = Trace(56);
            CheckRamp(rise, 0, 255, 37, "rise in darkness");
            Require(rise[rise.Length - 1] == 255, "dark adaptation must settle at exact full strength");

            Fill(source, (x, y) => new Color32(220, 220, 220, 255));
            var fall = Trace(45);
            CheckRamp(fall, 255, 0, 25, "fade in sustained light");
            Require(fall[fall.Length - 1] == 0, "bright adaptation must settle at exact zero");
            Graphics.Blit(source, baseline);
            Require(Read(output).SequenceEqual(Read(baseline)), "settled bright output must be pixel-identical");

            // A uniformly lit gray wall (~linear 0.030) is normal exposure: after a
            // dark scene the effect must release fully and return the exact source color.
            Fill(source, (x, y) => new Color32(24, 23, 22, 255));
            Frame(50);
            Require(Read(previous)[0].a == 255, "gray regression needs full dark adaptation first");
            Fill(source, (x, y) => new Color32(48, 48, 48, 255));
            Frame(40);
            Graphics.Blit(source, baseline);
            Require(Read(previous)[0].a == 0 && Read(output).SequenceEqual(Read(baseline)),
                $"uniform lit gray must return the exact original color, strength {Read(previous)[0].a}");

            // Close midtones must stay readable in a dark scene: two gray patches
            // (sRGB 75/87, actual linear ~0.070/0.095) on dark geometry. Measure the
            // output interval in linear via a half-float target; 8-bit linear bytes
            // are too coarse to separate a ~0.56 slope from the ~0.63 target.
            Fill(source, (x, y) => x < 8 && y < 8 ? new Color32(75, 75, 75, 255)
                : x >= 16 && x < 24 && y < 8 ? new Color32(87, 87, 87, 255) : new Color32(24, 23, 22, 255));
            Graphics.Blit(Texture2D.blackTexture, previous);
            Frame(50);
            Require(Read(previous)[0].a == 255, "midtone check needs full dark adaptation");
            var precise = Target(80, 60, RenderTextureFormat.ARGBHalf);
            try
            {
                CatsEyeRender.Frame(source, previous, current, precise, material, .016f);
                (previous, current) = (current, previous);
                var linear = ReadLinear(precise);
                float loIn = Mathf.GammaToLinearSpace(75 / 255f), hiIn = Mathf.GammaToLinearSpace(87 / 255f);
                float loOut = linear[0], hiOut = linear[16];
                var slope = (hiOut - loOut) / (hiIn - loIn);
                Require(slope >= 0.63f, $"close midtones must stay readable: slope {slope:F3} < 0.63");
                Require(loOut > loIn && hiOut > hiIn && loOut <= 2f * loIn + 0.001f && hiOut <= 2f * hiIn + 0.001f,
                    "midtone lift must stay within the 2x linear cap");
                Debug.Log($"Cat's Eye midtones: {loIn:F4}->{loOut:F4}, {hiIn:F4}->{hiOut:F4}, slope {slope:F3}");
            }
            finally { UnityEngine.Object.DestroyImmediate(precise); }
            Debug.Log($"Cat's Eye ramps: rise {string.Join(",", rise)}; fall {string.Join(",", fall)}");

            byte[] Trace(int frames)
            {
                var trace = new byte[frames];
                for (var i = 0; i < frames; ++i) { Frame(1); trace[i] = Read(previous)[0].a; }
                return trace;
            }

            void CheckRamp(byte[] trace, byte from, byte to, int nominalFrames, string label)
            {
                var span = from - to;
                var start = -1; var end = -1;
                for (var i = 0; i < trace.Length; ++i)
                {
                    if (start < 0 && trace[i] != from) start = i - 1;
                    if (start >= 0 && trace[i] == to) { end = i; break; }
                }
                Require(start >= 5 && start <= 10,
                    $"{label}: ~0.12s direction delay expected, change began at frame {start + 1}");
                Require(end > start && end - start >= nominalFrames - 7 && end - start <= nominalFrames + 8,
                    $"{label}: ramp took {end - start} frames, expected about {nominalFrames}");
                float Progress(int i) => (float)(from - trace[i]) / span;
                // Round to the nearest frame so fractional quarter positions do not
                // bias the sampled progress toward the ramp start.
                int At(float fraction) => start + (int)Math.Round((end - start) * fraction, MidpointRounding.AwayFromZero);
                var quarter = Progress(At(0.25f));
                var half = Progress(At(0.5f));
                var last = Progress(At(0.75f));
                Require(quarter <= 0.18f, $"{label}: first quarter moved {quarter:P0}, expected well under 25%");
                Require(Math.Abs(half - 0.5f) <= 0.06f, $"{label}: mid-ramp progress {half:P0}, expected about 50%");
                Require(last >= 0.82f, $"{label}: last quarter progress {last:P0}, expected near the endpoint");
            }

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

    private static float[] ReadLinear(RenderTexture target)
    {
        RenderTexture.active = target;
        var texture = new Texture2D(target.width, target.height, TextureFormat.RGBAFloat, false, true);
        try
        {
            texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
            return texture.GetPixels().Select(c => c.r).ToArray();
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Cat's Eye: " + message);
    }
}
