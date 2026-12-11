Shader "UtilitySorcery/ClairvoyanceDepth"
{
    Properties
    {
        _MainTex ("Creature classification mask", 2D) = "white" {}
        _DiagnosticAlpha ("Diagnostic opacity", Range(0,1)) = 0.65
        [HideInInspector] _StyleRevision ("Style revision", Float) = 5
        _ShowClassification ("Cyan/magenta diagnostic", Float) = 0
        _FactionTint ("Faction tint", Color) = (0.73,0.34,0.34,1)
        _EffectStrength ("Effect strength", Range(0,1)) = 1
        _HiddenDepthHalfDistance ("Hidden depth half distance in metres", Float) = 3.5
        _HiddenDepthFloor ("Minimum hidden depth multiplier", Range(0,1)) = 0.28
        _HiddenFeatherPixels ("Hidden silhouette feather in pixels", Float) = 1.25
        _RuneTint ("Shared clairvoyance rune tint", Color) = (1,0.8235294,0.4705882,1)
        _VisibleOutline ("Visible outline opacity", Range(0,1)) = 0.58
        _HiddenOutline ("Hidden outline opacity", Range(0,1)) = 0.78
        _OutlineBacking ("Outer dark contrast opacity", Range(0,1)) = 0.5
        _HiddenJitterPixels ("Hidden jitter amplitude in pixels", Float) = 0.85
        _HiddenPulseAmount ("Hidden pulse amount", Range(0,1)) = 0.08
        _HiddenTremorHz ("Hidden tremor frequency", Float) = 1.8
        _HiddenBlurMix ("Hidden wide feather blend", Range(0,1)) = 0.35
        _StyleTime ("Unscaled style time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        // The target has its own depth attachment. Nearest creature pixel wins;
        // overlapping armor, weapons, limbs and submeshes cannot amplify alpha.
        Pass
        {
            Name "CLASSIFY"
            ZTest LEqual
            ZWrite On
            Cull Back
            Blend Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float _DiagnosticAlpha, _ShowClassification, _EffectStrength;
            float _HiddenDepthHalfDistance, _HiddenDepthFloor;
            float4 _FactionTint;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 screen : TEXCOORD0;
                float eyeDepth : TEXCOORD1;
                float3 viewNormal : TEXCOORD2;
                float3 viewPosition : TEXCOORD3;
            };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.screen = ComputeScreenPos(o.pos);
                o.viewPosition = UnityObjectToViewPos(v.vertex);
                o.eyeDepth = -o.viewPosition.z;
                o.viewNormal = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(v.normal));
                return o;
            }
            float SceneEyeDepth(float raw)
            {
                if (unity_OrthoParams.w > 0.5)
                {
                    #if defined(UNITY_REVERSED_Z)
                    raw = 1.0 - raw;
                    #endif
                    return lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
                }
                // Unity supplies _ZBufferParams for the current graphics API,
                // including reversed Z. Compare metres, not raw device depths.
                return LinearEyeDepth(raw);
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float raw = SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screen));
                float sceneEye = SceneEyeDepth(raw);
                float tolerance = 0.06 + i.eyeDepth * 0.003;
                bool hidden = i.eyeDepth > sceneEye + tolerance;
                if (_ShowClassification > 0.5)
                    return fixed4(hidden ? float3(0.95, 0.16, 0.82) : float3(0.08, 0.85, 1.0), _DiagnosticAlpha);

                // Same depth classification as stage one. Native texture is
                // preserved on exposed surfaces; only grazing angles glow.
                float3 viewDir = unity_OrthoParams.w > 0.5
                    ? float3(0,0,1) : normalize(-i.viewPosition);
                float rim = pow(1.0 - saturate(dot(normalize(i.viewNormal), viewDir)), 2.4);
                // Preserve the verified visible rim exactly. Hidden fragments
                // fade with the eye-space gap from the nearest scene surface,
                // not with total camera distance or number of intervening walls.
                float gap = max(0.0, i.eyeDepth - sceneEye - tolerance - 0.20);
                float depthFade = lerp(_HiddenDepthFloor, 1.0,
                    exp2(-gap / max(0.01, _HiddenDepthHalfDistance)));
                float alpha = (hidden ? (0.105 + 0.035 * rim) * depthFade
                    : (0.012 + 0.20 * rim)) * saturate(_EffectStrength);
                // Explicit coverage even when fill alpha approaches zero:
                // empty = 0, visible = 32/255 + alpha, hidden = 128/255 + alpha.
                // The offsets are exactly representable in the ARGB32 mask.
                // Diagnostic output still uses the original straight alpha.
                return fixed4(_FactionTint.rgb, hidden ? (128.0/255.0) + alpha : (32.0/255.0) + alpha);
            }
            ENDCG
        }
        Pass
        {
            Name "COMPOSITE"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _ShowClassification, _HiddenFeatherPixels, _EffectStrength;
            float4 _RuneTint;
            float _VisibleOutline, _HiddenOutline, _OutlineBacking;
            float _HiddenJitterPixels, _HiddenPulseAmount, _HiddenTremorHz, _HiddenBlurMix, _StyleTime;

            float Covered(float4 mask) { return step(0.10, mask.a); }
            float IsHidden(float4 mask) { return step(0.5, mask.a); }
            float HiddenAlpha(float4 mask)
            {
                return IsHidden(mask) * max(0.0, mask.a - (128.0/255.0));
            }
            float4 HiddenPremult(float4 mask)
            {
                float alpha = HiddenAlpha(mask);
                return float4(mask.rgb * alpha, alpha);
            }
            float EdgeSignal(float4 mask)
            {
                if (Covered(mask) < 0.5) return 0.0;
                // Hidden alpha already contains depth fade. Estimate its
                // attenuation without amplifying distant silhouettes to full
                // brightness; sqrt keeps the contour easier to see than fill.
                float fade = saturate(_EffectStrength);
                float depth = saturate(HiddenAlpha(mask) / max(0.0001, 0.12 * fade));
                return fade * lerp(_VisibleOutline, _HiddenOutline * sqrt(depth), IsHidden(mask));
            }
            // Slowly drifting field plus brief coherent kicks. Time is supplied
            // by the local controller. No per-pixel random flashing.
            float2 HiddenTremor(float2 uv)
            {
                float phase = _StyleTime * _HiddenTremorHz * 6.2831853;
                float2 q = uv * float2(31.0, 39.0);
                float kick = pow(saturate(sin(phase * 0.73 + q.y * 0.19)), 8.0);
                float2 wave = float2(sin(q.y + phase + sin(q.x * 0.4)),
                    cos(q.x * 0.75 - phase * 0.63 + q.y * 0.25));
                return clamp(wave * 0.60 + float2(kick * 0.40, -kick * 0.25), -1.0, 1.0)
                    * _HiddenJitterPixels;
            }

            float HiddenPulse(float2 uv)
            {
                return 1.0 + _HiddenPulseAmount * sin(_StyleTime * 2.1 + uv.x * 17.0 + uv.y * 13.0);
            }

            // Decode point-sampled classes first, then interpolate only actual
            // coverage and premultiplied color. This avoids inventing visible
            // or hidden pixels by interpolating the encoded alpha class IDs.
            float3 ShiftWeights(float pixels)
            {
                float shift = clamp(pixels / 2.0, -0.45, 0.45);
                return float3(0.25 - shift * 0.5, 0.5, 0.25 + shift * 0.5);
            }

            float4 HiddenWideFeather(float2 uv, float4 center, float2 texel, float2 jitter)
            {
                float3 wx = ShiftWeights(jitter.x);
                float3 wy = ShiftWeights(jitter.y);
                float2 d = texel * 2.0;
                return HiddenPremult(center) * wx.y * wy.y
                    + HiddenPremult(tex2D(_MainTex, uv + float2(-d.x,0))) * wx.x * wy.y
                    + HiddenPremult(tex2D(_MainTex, uv + float2(d.x,0))) * wx.z * wy.y
                    + HiddenPremult(tex2D(_MainTex, uv + float2(0,-d.y))) * wx.y * wy.x
                    + HiddenPremult(tex2D(_MainTex, uv + float2(0,d.y))) * wx.y * wy.z
                    + HiddenPremult(tex2D(_MainTex, uv - d)) * wx.x * wy.x
                    + HiddenPremult(tex2D(_MainTex, uv + d)) * wx.z * wy.z
                    + HiddenPremult(tex2D(_MainTex, uv + float2(-d.x,d.y))) * wx.x * wy.z
                    + HiddenPremult(tex2D(_MainTex, uv + float2(d.x,-d.y))) * wx.z * wy.x;
            }

            fixed4 frag(v2f_img i) : SV_Target
            {
                float4 center = tex2D(_MainTex, i.uv);
                if (_ShowClassification > 0.5) return center;
                float2 d = abs(_MainTex_TexelSize.xy) * _HiddenFeatherPixels;
                float4 a = tex2D(_MainTex, i.uv + float2(d.x, 0));
                float4 b = tex2D(_MainTex, i.uv - float2(d.x, 0));
                float4 c = tex2D(_MainTex, i.uv + float2(0, d.y));
                float4 e = tex2D(_MainTex, i.uv - float2(0, d.y));
                float4 f = tex2D(_MainTex, i.uv + d);
                float4 g = tex2D(_MainTex, i.uv - d);
                float4 h = tex2D(_MainTex, i.uv + float2(d.x, -d.y));
                float4 j = tex2D(_MainTex, i.uv + float2(-d.x, d.y));
                float neighbors = (2.0 * (Covered(a)+Covered(b)+Covered(c)+Covered(e))
                    + Covered(f)+Covered(g)+Covered(h)+Covered(j)) / 12.0;

                float4 fill;
                float pulse = 1.0;
                float ghostMotion = 0.0;
                if (Covered(center) > 0.5 && IsHidden(center) < 0.5)
                    fill = float4(center.rgb, max(0.0, center.a - (32.0/255.0)));
                else
                {
                    float4 sum = HiddenPremult(center) * 4.0
                        + (HiddenPremult(a)+HiddenPremult(b)+HiddenPremult(c)+HiddenPremult(e))*2.0
                        + HiddenPremult(f)+HiddenPremult(g)+HiddenPremult(h)+HiddenPremult(j);
                    float4 narrow = sum / 16.0;
                    // Extra samples only near hidden fragments, never over a
                    // visible body or across the full empty screen.
                    if (sum.a > 0.00001)
                    {
                        float2 jitter = HiddenTremor(i.uv);
                        float4 wide = HiddenWideFeather(i.uv, center, abs(_MainTex_TexelSize.xy), jitter);
                        float4 mixed = lerp(narrow, wide, _HiddenBlurMix);
                        pulse = HiddenPulse(i.uv);
                        ghostMotion = clamp((wide.a - narrow.a) / max(0.01, narrow.a + wide.a), -1.0, 1.0);
                        fill = float4(mixed.rgb / max(mixed.a, 0.00001), saturate(mixed.a * pulse));
                    }
                    else fill = 0.0;
                }

                float edgeAlpha;
                float3 edgeColor;
                if (Covered(center) > 0.5)
                {
                    // Shape edge, not the visible/hidden transition at the wall.
                    // A one-pixel gold inner stroke works on both bright and dark
                    // scenes while preserving faction color in the silhouette.
                    edgeAlpha = saturate((1.0-neighbors)*2.5) * EdgeSignal(center);
                    // The stable gold core stays on the true silhouette.
                    // Hidden edges gently flutter in strength with the
                    // moving feather, without redrawing a displaced body.
                    if (IsHidden(center) > 0.5)
                        edgeAlpha *= pulse * (1.0 + 0.22 * ghostMotion);
                    edgeAlpha = saturate(edgeAlpha);
                    edgeColor = _RuneTint.rgb;
                }
                else
                {
                    // Thin darker outside keyline helps gold remain legible in
                    // fog, sunlight and Ashlands. No wide bloom or billboard.
                    float nearby = max(max(max(EdgeSignal(a),EdgeSignal(b)),max(EdgeSignal(c),EdgeSignal(e))),
                        max(max(EdgeSignal(f),EdgeSignal(g)),max(EdgeSignal(h),EdgeSignal(j))));
                    edgeAlpha = saturate(neighbors*2.0) * nearby * _OutlineBacking;
                    // Dark contrast backing remains stable in bright scenes.
                    edgeColor = _RuneTint.rgb * 0.12;
                }
                // Composite fill and edge once as straight alpha; never sum
                // opacity from overlapping submeshes or blend a black fringe.
                float alpha = edgeAlpha + fill.a*(1.0-edgeAlpha);
                float3 premult = edgeColor*edgeAlpha + fill.rgb*fill.a*(1.0-edgeAlpha);
                return float4(premult/max(alpha,0.00001), saturate(alpha));
            }
            ENDCG
        }
    }
    Fallback Off
}
