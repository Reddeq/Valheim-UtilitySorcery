Shader "UtilitySorcery/ClairvoyanceDepth"
{
    Properties
    {
        _MainTex ("Creature classification mask", 2D) = "white" {}
        _DiagnosticAlpha ("Diagnostic opacity", Range(0,1)) = 0.65
        [HideInInspector] _StyleRevision ("Style revision", Float) = 2
        _ShowClassification ("Cyan/magenta diagnostic", Float) = 0
        _FactionTint ("Faction tint", Color) = (0.73,0.34,0.34,1)
        _EffectStrength ("Effect strength", Range(0,1)) = 1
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
                // Straight alpha, written once to the nearest-fragment mask.
                // No bloom, additive stacking, noise or depth-distance fade.
                float alpha = hidden ? (0.115 + 0.045 * rim) : (0.012 + 0.20 * rim);
                return fixed4(_FactionTint.rgb, saturate(alpha * _EffectStrength));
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
            fixed4 frag(v2f_img i) : SV_Target { return tex2D(_MainTex, i.uv); }
            ENDCG
        }
    }
    Fallback Off
}
