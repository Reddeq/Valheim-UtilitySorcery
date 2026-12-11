Shader "UtilitySorcery/ClairvoyanceDepth"
{
    Properties
    {
        _MainTex ("Creature classification mask", 2D) = "white" {}
        _DiagnosticAlpha ("Diagnostic opacity", Range(0,1)) = 0.65
        [HideInInspector] _StyleRevision ("Style revision", Float) = 3
        _ShowClassification ("Cyan/magenta diagnostic", Float) = 0
        _FactionTint ("Faction tint", Color) = (0.73,0.34,0.34,1)
        _EffectStrength ("Effect strength", Range(0,1)) = 1
        _HiddenDepthHalfDistance ("Hidden depth half distance in metres", Float) = 3.5
        _HiddenDepthFloor ("Minimum hidden depth multiplier", Range(0,1)) = 0.28
        _HiddenFeatherPixels ("Hidden silhouette feather in pixels", Float) = 1.25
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
                // Encode hidden class in the upper half of the mask alpha.
                // Visible alpha never exceeds .212. The composite decodes it
                // before blending. Blend Off prevents submesh accumulation.
                return fixed4(_FactionTint.rgb, hidden ? 0.5 + alpha : alpha);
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
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _ShowClassification, _HiddenFeatherPixels;

            float HiddenAlpha(float4 mask)
            {
                return mask.a >= 0.5 ? max(0.0, mask.a - 0.5) : 0.0;
            }
            float4 HiddenPremult(float4 mask)
            {
                float alpha = HiddenAlpha(mask);
                return float4(mask.rgb * alpha, alpha);
            }
            fixed4 frag(v2f_img i) : SV_Target
            {
                float4 center = tex2D(_MainTex, i.uv);
                // Diagnostic colors and visible model pixels stay pixel-exact.
                if (_ShowClassification > 0.5 || (center.a > 0.0 && center.a < 0.5))
                    return center;
                float2 stepUV = abs(_MainTex_TexelSize.xy) * _HiddenFeatherPixels;
                // Small Gaussian-like 3x3 kernel; only hidden fragments contribute.
                // Premultiplied filtering avoids black fringes and double blending.
                // Visible pixels are never replaced by a nearby hidden silhouette.
                float4 sum = HiddenPremult(center) * 4.0;
                sum += HiddenPremult(tex2D(_MainTex, i.uv + float2(stepUV.x, 0))) * 2.0;
                sum += HiddenPremult(tex2D(_MainTex, i.uv - float2(stepUV.x, 0))) * 2.0;
                sum += HiddenPremult(tex2D(_MainTex, i.uv + float2(0, stepUV.y))) * 2.0;
                sum += HiddenPremult(tex2D(_MainTex, i.uv - float2(0, stepUV.y))) * 2.0;
                sum += HiddenPremult(tex2D(_MainTex, i.uv + stepUV));
                sum += HiddenPremult(tex2D(_MainTex, i.uv - stepUV));
                sum += HiddenPremult(tex2D(_MainTex, i.uv + float2(stepUV.x, -stepUV.y)));
                sum += HiddenPremult(tex2D(_MainTex, i.uv + float2(-stepUV.x, stepUV.y)));
                return float4(sum.rgb / max(sum.a, 0.00001), sum.a / 16.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
