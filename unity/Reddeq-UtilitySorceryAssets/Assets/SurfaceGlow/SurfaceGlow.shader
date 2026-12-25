Shader "UtilitySorcery/SurfaceGlow"
{
    Properties
    {
        _Color ("Energy Color", Color) = (0.333333, 0.811765, 1, 1)
        _Opacity ("Opacity", Range(0, 0.6)) = 0.16
        _Intensity ("Intensity", Range(0, 3)) = 0.8
        _Pulse ("Pulse", Range(0, 0.5)) = 0.08
    }
    SubShader
    {
        // Blend after opaque/alpha-tested geometry, before Unity switches to the
        // unjittered transparent projection used by Valheim's temporal AA.
        Tags { "Queue"="AlphaTest+50" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 position : SV_POSITION; float3 normal : TEXCOORD0; float3 view : TEXCOORD1; };
            fixed4 _Color;
            float _Opacity, _Intensity, _Pulse;
            v2f vert(appdata v)
            {
                v2f o;
                o.normal = UnityObjectToWorldNormal(v.normal);
                // A world-space millimetre keeps the shell off the original depth
                // surface regardless of the object's scale; Offset also covers grazing angles.
                float3 worldPosition = mul(unity_ObjectToWorld, v.vertex).xyz + normalize(o.normal) * 0.001;
                o.position = UnityWorldToClipPos(worldPosition);
                o.view = _WorldSpaceCameraPos - worldPosition;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float rim = pow(1 - saturate(abs(dot(normalize(i.normal), normalize(i.view)))), 2.5);
                float pulse = 1 + _Pulse * sin(_Time.y * 1.3);
                return fixed4(_Color.rgb * _Intensity * pulse * (0.8 + 1.2 * rim), _Opacity * (0.4 + 0.6 * rim));
            }
            ENDCG
        }
    }
    Fallback Off
}
