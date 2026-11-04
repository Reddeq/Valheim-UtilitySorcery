Shader "UtilitySorcery/DreamArenaGround"
{
    Properties
    {
        _GrassTex ("Grass", 2D) = "white" {}
        _DirtTex ("Dirt", 2D) = "white" {}
        _RockTex ("Rock", 2D) = "white" {}
        _TerrainArray ("Vanilla terrain albedo", 2DArray) = "" {}
        _TerrainLayers ("Grass, dirt, rock slices", Vector) = (0,3,4,0)
        _GrassTint ("Grass tint", Color) = (1,1,1,1)
        _DirtTint ("Dirt tint", Color) = (1,1,1,1)
        _RockTint ("Rock tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Back
        ZWrite On
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Standard fullforwardshadows
        #pragma multi_compile_local __ ARENA_TERRAIN_ARRAY
        #include "UnityCG.cginc"
        sampler2D _GrassTex, _DirtTex, _RockTex;
        UNITY_DECLARE_TEX2DARRAY(_TerrainArray);
        float4 _TerrainLayers;
        fixed4 _GrassTint, _DirtTint, _RockTint;
        struct Input { float2 uv_GrassTex; float4 color : COLOR; };
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            float3 weights = max(i.color.rgb, 0);
            weights /= max(dot(weights, float3(1,1,1)), .0001);
            #if defined(ARENA_TERRAIN_ARRAY)
            fixed3 grass = UNITY_SAMPLE_TEX2DARRAY(_TerrainArray, float3(i.uv_GrassTex, _TerrainLayers.x)).rgb;
            fixed3 dirt = UNITY_SAMPLE_TEX2DARRAY(_TerrainArray, float3(i.uv_GrassTex, _TerrainLayers.y)).rgb;
            fixed3 rock = UNITY_SAMPLE_TEX2DARRAY(_TerrainArray, float3(i.uv_GrassTex, _TerrainLayers.z)).rgb;
            #else
            fixed3 grass = tex2D(_GrassTex, i.uv_GrassTex).rgb;
            fixed3 dirt = tex2D(_DirtTex, i.uv_GrassTex).rgb;
            fixed3 rock = tex2D(_RockTex, i.uv_GrassTex).rgb;
            #endif
            o.Albedo = grass * _GrassTint.rgb * weights.r + dirt * _DirtTint.rgb * weights.g + rock * _RockTint.rgb * weights.b;
            o.Metallic = 0;
            o.Smoothness = 0;
            o.Occlusion = 1;
            // Source terrain textures may encode data in alpha. Ground never cuts out.
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback Off
}
