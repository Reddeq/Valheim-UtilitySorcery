using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // Compiled into both the mod and the graphics fixture. No editor APIs.
    internal static class CatsEyeRender
    {
        internal const int PassCount = 3;
        internal const int ExperimentalWidth = 256, ExperimentalHeight = 128;
        private static readonly int CoverageSize = Shader.PropertyToID("_CoverageSize"),
            Previous = Shader.PropertyToID("_Previous"), Adaptation = Shader.PropertyToID("_Adaptation"),
            DeltaTime = Shader.PropertyToID("_DeltaTime");

        internal static void Frame(Texture source, Texture previous, RenderTexture current,
            RenderTexture destination, Material material, float dt,
            RenderTexture cachedCoverage = null, bool refreshCoverage = true)
        {
            bool experimental = material.HasProperty("_Experimental") && material.GetFloat("_Experimental") > .5f;
            int width = experimental ? ExperimentalWidth : Mathf.NextPowerOfTwo((source.width + 3) / 4);
            int height = experimental ? ExperimentalHeight : Mathf.NextPowerOfTwo((source.height + 3) / 4);
            bool useCache = experimental && cachedCoverage;
            var descriptor = new RenderTextureDescriptor(width, height, current.format, 0)
            { sRGB = false, useMipMap = true, autoGenerateMips = false, msaaSamples = 1, mipCount = -1 };
            var coverage = useCache ? cachedCoverage : RenderTexture.GetTemporary(descriptor);
            try
            {
                coverage.filterMode = FilterMode.Bilinear;
                material.SetVector(CoverageSize, new Vector4(width, height, 0, 0));
                if (!useCache || refreshCoverage)
                {
                    Graphics.Blit(source, coverage, material, 0);
                    coverage.GenerateMips();
                }
                material.SetTexture(Previous, previous);
                material.SetFloat(DeltaTime, dt);
                Graphics.Blit(coverage, current, material, 1);
                material.SetTexture(Adaptation, current);
                Graphics.Blit(source, destination, material, 2);
            }
            finally { if (!useCache) RenderTexture.ReleaseTemporary(coverage); }
        }
    }
}
