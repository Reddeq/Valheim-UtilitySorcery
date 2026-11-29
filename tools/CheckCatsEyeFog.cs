using System;
using UnityEditor.SceneManagement;
using UnityEngine;

// Runs only in the disposable Unity project staged by BuildCatsEye.ps1.
public static class CheckCatsEyeFog
{
    public static void Build() { CatsEyeBuild.Build(); Run(); }
    public static void Verify() { CatsEyeBuild.Verify(); Run(); }

    private static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Weather camera").AddComponent<Camera>();
        camera.enabled = false;
        camera.renderingPath = RenderingPath.Forward;
        var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
        wall.transform.position = Vector3.forward * 40;
        wall.transform.localScale = Vector3.one * 100;
        var material = new Material(Shader.Find("Unlit/Texture")) { mainTexture = Texture2D.blackTexture };
        wall.GetComponent<Renderer>().sharedMaterial = material;
        camera.targetTexture = new RenderTexture(32, 32, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
        int Sample()
        {
            camera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = camera.targetTexture;
            pixel.ReadPixels(new Rect(16, 16, 1, 1), 0, 0);
            pixel.Apply();
            RenderTexture.active = previous;
            return pixel.GetPixels32()[0].r;
        }

        var type = Type.GetType("ReddeqsUtilitySorcery.Effects.CatsEyeWeatherFog, Assembly-CSharp", true);
        RenderSettings.fogColor = Color.white;
        foreach (var mode in new[] { FogMode.ExponentialSquared, FogMode.Exponential, FogMode.Linear })
        {
            RenderSettings.fogMode = mode;
            RenderSettings.fogDensity = .035f;
            RenderSettings.fogStartDistance = 0;
            RenderSettings.fogEndDistance = 52;
            RenderSettings.fog = false;
            int clear = Sample();
            RenderSettings.fog = true;
            int normal = Sample();
            var effect = (MonoBehaviour)camera.gameObject.AddComponent(type);
            effect.runInEditMode = true;
            int thin = Sample(), repeat = Sample();
            if (!RenderSettings.fog || RenderSettings.fogDensity != .035f || RenderSettings.fogEndDistance != 52)
                throw new InvalidOperationException("Cat's Eye leaked fog settings after camera render");
            RenderSettings.fog = false;
            if (Sample() != clear || RenderSettings.fog) throw new InvalidOperationException("Cat's Eye introduced fog in clear weather");
            RenderSettings.fog = true;
            UnityEngine.Object.DestroyImmediate(effect);
            int restored = Sample();
            if (!(normal > clear + 60 && thin > clear + 10 && thin < normal - 25 && thin == repeat && restored == normal))
                throw new InvalidOperationException($"Cat's Eye {mode}: expected partial clearing, got {clear}/{normal}/{thin}/{repeat}/{restored}");
            Debug.Log($"Cat's Eye {mode} fog at 40 m: {normal} -> {thin} -> {restored} (clear: {clear})");
        }
    }
}
