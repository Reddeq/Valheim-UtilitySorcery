Shader "UtilitySorcery/ClairvoyanceDepth"
{
    Properties
    {
        _MainTex ("Creature classification mask", 2D) = "white" {}
        _DiagnosticAlpha ("Diagnostic opacity", Range(0,1)) = 0.65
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
            float _DiagnosticAlpha;
            struct appdata { float4 vertex : POSITION; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 screen : TEXCOORD0;
                float eyeDepth : TEXCOORD1;
            };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.screen = ComputeScreenPos(o.pos);
                o.eyeDepth = -UnityObjectToViewPos(v.vertex).z;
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
                return fixed4(hidden ? float3(0.95, 0.16, 0.82) : float3(0.08, 0.85, 1.0), _DiagnosticAlpha);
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
