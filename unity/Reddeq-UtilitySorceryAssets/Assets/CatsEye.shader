Shader "Hidden/UtilitySorcery/CatsEye"
{
    Properties
    {
        _MainTex ("Scene", 2D) = "black" {}
        _Previous ("Previous Adaptation", 2D) = "black" {}
        _Adaptation ("Adaptation", 2D) = "black" {}
        _DeltaTime ("Delta Time", Float) = 0
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Previous, _Adaptation;
        float _DeltaTime;

        float3 SceneLinear(float3 rgb)
        {
            #if defined(UNITY_COLORSPACE_GAMMA)
                return GammaToLinearSpace(rgb);
            #else
                return rgb;
            #endif
        }
        // R stores the adaptation phase; the visible strength is the eased phase.
        float AdaptStrength(float phase)
        {
            return smoothstep(0.0, 1.0, phase);
        }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Coverage
            #pragma target 3.0
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _MainTex_TexelSize;
            float4 _CoverageSize;

            bool HasSceneGeometry(float2 uv)
            {
                #if UNITY_UV_STARTS_AT_TOP
                    if (_MainTex_TexelSize.y < 0.0) uv.y = 1.0 - uv.y;
                #endif
                float depth = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0));
                #if defined(UNITY_REVERSED_Z)
                    return depth > 0.000001;
                #else
                    return depth < 0.999999;
                #endif
            }

            float4 Coverage(v2f_img input) : SV_Target
            {
                // One vote per source pixel; padded pixels and sky cast no votes.
                float2 first = floor(input.uv * _CoverageSize.xy) * 4.0;
                float2 size = _MainTex_TexelSize.zw;
                if (any(first >= size)) return 0;
                float3 counts = 0;
                [unroll] for (int y = 0; y < 4; ++y)
                {
                    [unroll] for (int x = 0; x < 4; ++x)
                    {
                        float2 pixel = first + float2(x, y);
                        if (all(pixel < size))
                        {
                            counts.b += 1.0;
                            float2 uv = (pixel + 0.5) / size;
                            if (HasSceneGeometry(uv))
                            {
                                counts.g += 1.0;
                                float3 scene = SceneLinear(tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb);
                                counts.r += smoothstep(0.005, 0.080, dot(scene, float3(0.2126, 0.7152, 0.0722)));
                            }
                        }
                    }
                }
                return float4(counts / 16.0, 1);
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Meter
            #pragma target 3.0
            float4 Meter(v2f_img input) : SV_Target
            {
                // POT mip chain: the last level averages all tile counts equally.
                float3 counts = tex2Dlod(_MainTex, float4(0.5, 0.5, 0, 16)).rgb;
                float3 history = tex2D(_Previous, float2(0.5, 0.5)).rgb;
                // Looking at almost pure sky is not a valid exposure update.
                float confidence = smoothstep(1.0 / 12.0, 0.25, counts.g / max(counts.b, 0.00001));
                if (confidence <= 0) return float4(history.r, 0, 0, AdaptStrength(history.r));
                float target = 1.0 - smoothstep(0.055, 0.23, counts.r / counts.g);
                float dt = _DeltaTime * confidence;
                float delta = target - history.r;
                // G/B track how long the change has kept the same direction.
                // Ignore small fluctuations, but let the endpoints settle exactly.
                float quietBand = (target <= 0 || target >= 1) ? 0 : 0.025;
                float2 direction = float2(delta > quietBand ? 1.0 : 0.0, delta < -quietBand ? 1.0 : 0.0);
                float2 persistence = saturate((history.gb + dt / 0.12) * direction);
                float next = history.r;
                if (max(persistence.x, persistence.y) >= 1.0)
                    next += clamp(delta, -2.5 * dt, 1.7 * dt);
                return float4(next, persistence, AdaptStrength(next));
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Enhance
            #pragma target 3.0
            float4 Enhance(v2f_img input) : SV_Target
            {
                float4 scene = tex2D(_MainTex, input.uv);
                float strength = tex2D(_Adaptation, float2(0.5, 0.5)).a;
                if (strength <= 0) return scene;

                float3 linearScene = SceneLinear(scene.rgb);
                float peak = max(linearScene.r, max(linearScene.g, linearScene.b));
                // Preserve highlights and actual black. Multiply rather than
                // adding a veil; the same gain on all channels preserves hue.
                if (peak <= 0 || peak >= 0.13) return scene;
                // Linear shadow falloff squared: the lift fades smoothly to zero at
                // the protected highlight edge, and nearby midtones keep a steeper,
                // more readable spacing than the old smoothstep/(1+12*peak) curve.
                // One gain for all channels preserves hue; black and highlights stay gated.
                float shadows = 1.0 - peak / 0.13;
                float gain = 1.0 + strength * shadows * shadows;
                float3 lifted = linearScene * gain;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    lifted = LinearToGammaSpace(lifted);
                #endif
                return float4(lifted, scene.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
