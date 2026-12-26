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
        _BoltCloud ("Cloud UV at discharge and UV scale", Vector) = (0,0,1,1)
        _BoltDepth ("Discharge depth in cloud", Range(0,1)) = 0
        _Channel ("Lightning channel strength", Range(0,1)) = 1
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
            #pragma multi_compile_local _ TRANCE_LIGHTNING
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

            #if defined(TRANCE_LIGHTNING)
            float4 _BoltCloud, _BoltSpans[6];
            float _Channel, _BoltDepth;

            // Sample the moving mist itself, with two closer, rotated scales of
            // the same texture to break up the silhouette in front of the bolt.
            float density(float2 uv)
            {
                float2 q = uv - .5;
                float2 curls = float2(q.x + q.y, q.y - q.x);
                float body = tex2D(_NoiseTex, uv).a;
                // Native sampler repeats. Wrapping with frac breaks mip derivatives at seams.
                float billows = tex2D(_NoiseTex, .47 + curls * 2.45).a;
                float wisps = tex2D(_NoiseTex, .61 + q.yx * 9.7).a;
                return smoothstep(.19, .68, dot(float3(body, billows, wisps), float3(.28,.50,.22)));
            }

            float4 discharge(float2 p, float4 tint)
            {
                bool filament = p.x > 1;
                if (filament) p.x -= 2;
                float2 uv = _BoltCloud.xy + p * _BoltCloud.zw;
                float fog = density(uv);
                float transmission = exp2(-4.2 * fog * fog);
                if (filament)
                {
                    // Parts of the hot channel break through the middle layer;
                    // only the thickest foreground knots hide its white centre.
                    float visible = exp2(-(1.6 + 4.5 * _BoltDepth) * fog * fog * fog);
                    visible *= 1 - .96 * smoothstep(.5, .99, _BoltDepth);
                    return float4(tint.rgb * 2.4, saturate(tint.a * visible * 1.28) * _Channel);
                }

                // Sample distinct channel spans, not a polyline joining unrelated forks.
                // A deeper source spreads light further while losing its sharp core.
                float2 ray = 0;
                float energy = 0;
                float focus = lerp(970, 395, _BoltDepth);
                [unroll] for (int k = 0; k < 6; k++)
                {
                    float2 a = _BoltSpans[k].xy - p;
                    float2 span = _BoltSpans[k].zw - _BoltSpans[k].xy;
                    float2 toward = a + span * saturate(-dot(a,span) / max(dot(span,span), .00001));
                    float weight = rcp(1 + focus * dot(toward,toward));
                    energy += weight;
                    ray += toward * weight;
                }
                ray = ray / energy * _BoltCloud.zw;
                energy *= lerp(.90, .54, _BoltDepth);
                energy = min(energy, 2.45);
                // Sample toward the light for rim illumination and occlusion by
                // intervening banks. The finer core dies before the scattered light.
                float nearFog = density(uv + ray * .16);
                float blocker = density(uv + ray * .48);
                float shadow = exp2(-2.8 * (nearFog + blocker) * saturate(12 * length(ray)));
                float rim = max(0, fog - nearFog);
                float light = energy * (.26 + .72 * transmission) * (.28 + shadow) + rim * shadow * 2.5;
                // In deep flashes the cloud, not the almost invisible filament, is the light source.
                light += smoothstep(.55, .95, _BoltDepth) * .32 * energy * (.5 + fog);
                float3 ambient = float3(.055,.078,.115) + tint.rgb * .05;
                float3 rgb = ambient + (tint.rgb + .13) * light;
                float fade = (1 - smoothstep(.18, .365, length(p))) * smoothstep(.06,.42,energy * (.8 + .5 * fog));
                return float4(rgb, tint.a * fade * (.48 + .42 * fog));
            }
            #endif

            fixed4 frag(v2f i) : SV_Target
            {
                #if defined(TRANCE_LIGHTNING)
                fixed4 c = discharge(i.uv, i.color);
                #else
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
                #endif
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
