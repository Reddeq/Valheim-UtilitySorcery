Shader "UtilitySorcery/DreamArenaGround"
{
    Properties
    {
        _GrassTex ("Grass", 2D) = "white" {}
        _DirtTex ("Dirt", 2D) = "white" {}
        _RockTex ("Rock", 2D) = "white" {}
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
        #pragma target 3.0
        #pragma surface surf Standard fullforwardshadows
        sampler2D _GrassTex, _DirtTex, _RockTex;
        fixed4 _GrassTint, _DirtTint, _RockTint;
        struct Input { float2 uv_GrassTex; float4 color : COLOR; };
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            float3 weights = max(i.color.rgb, 0);
            weights /= max(dot(weights, float3(1,1,1)), .0001);
            o.Albedo = tex2D(_GrassTex, i.uv_GrassTex).rgb * _GrassTint.rgb * weights.r
                + tex2D(_DirtTex, i.uv_GrassTex).rgb * _DirtTint.rgb * weights.g
                + tex2D(_RockTex, i.uv_GrassTex).rgb * _RockTint.rgb * weights.b;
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
