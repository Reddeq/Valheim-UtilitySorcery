Shader "UtilitySorcery/TranceFogUI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Font or mist texture", 2D) = "white" {}
        _NoiseTex ("Small noise texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Reveal ("Text reveal", Range(0,1)) = 1
        _Mode ("0=text, 1=mist", Float) = 0
        _ClearCenter ("Mist clearing center (local pixels)", Vector) = (0,0,0,0)
        _ClearRadius ("Mist clearing radius (local pixels)", Vector) = (260,460,0,0)
        _ClearStrength ("Mist clearing intensity", Range(0,1)) = 0
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent"
            "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 local : TEXCOORD1;
                float4 world : TEXCOORD2;
            };

            sampler2D _MainTex, _NoiseTex;
            fixed4 _Color;
            float4 _MainTex_ST;
            float4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _ClearCenter, _ClearRadius;
            float _Reveal, _Mode, _ClearStrength;

            v2f vert(appdata v)
            {
                v2f o;
                o.world = v.vertex;
                o.local = v.vertex.xy;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = (tex2D(_MainTex, i.uv) + _TextureSampleAdd) * i.color;
                if (_Mode < 0.5)
                {
                    // No per-glyph vertex effect or extra shadow/outline copies.
                    // A tiny shared noise atlas makes the letters emerge in wisps.
                    float2 p = i.local * .018 + float2(.17, .31);
                    float noise = tex2D(_NoiseTex, p).r;
                    float edge = noise * .70 + .08;
                    float visible = smoothstep(edge, edge + .24, _Reveal);
                    c.a *= lerp(visible, 1.0, step(.999, _Reveal));
                }
                else
                {
                    // Each existing moving RawImage clears the SAME screen-space
                    // writing region. No new fog layers or full-screen passes.
                    float2 delta = (i.local - _ClearCenter.xy) /
                        max(_ClearRadius.xy, float2(1.0, 1.0));
                    float distanceFromWriting = length(delta);
                    float clearing = 1.0 - smoothstep(.55, 1.28, distanceFromWriting);
                    c.a *= 1.0 - .66 * clearing * saturate(_ClearStrength);
                }
                #ifdef UNITY_UI_CLIP_RECT
                    c.a *= UnityGet2DClipping(i.world.xy, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(c.a - 0.001);
                #endif
                return c;
            }
            ENDCG
        }
    }
    Fallback "UI/Default"
}
