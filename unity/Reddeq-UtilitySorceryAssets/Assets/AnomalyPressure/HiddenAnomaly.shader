Shader "Hidden/UtilitySorcery/HiddenAnomaly"
{
    Properties
    {
        _MainTex ("Live viewpoint", 2D) = "black" {}
        _Web ("Crack web", Float) = 0
        _ZWrite ("Depth write", Float) = 1
        _SrcBlend ("Source blend", Float) = 1
        _DstBlend ("Destination blend", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent-5" "RenderType"="TransparentCutout" "IgnoreProjector"="True" }
        Cull Off ZWrite [_ZWrite] ZTest LEqual
        Blend [_SrcBlend] [_DstBlend]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex; float _Web;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 bevel : TEXCOORD1; fixed4 color : COLOR; };
            struct v2f { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float2 bevel : TEXCOORD1; fixed4 color : COLOR; };
            v2f vert(appdata v)
            {
                v2f o; o.position=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.bevel=v.bevel; o.color=v.color; return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                if(_Web>.5)return i.color;
                float edge=min(i.bevel.x,1.0-i.bevel.x);
                float bevel=1.0-smoothstep(0.0,0.10,edge);
                float turn=i.bevel.x<.5?-1.0:1.0;
                // Glass-like refraction: a narrow bright bevel and a darker
                // inner side accent the actual scene discontinuity, not a drawn rim.
                fixed3 scene=tex2D(_MainTex,saturate(i.uv+float2(turn*.078*bevel,0))).rgb;
                float inner=smoothstep(.012,.065,edge)*(1.0-smoothstep(.065,.14,edge));
                scene=scene*(1.0-.30*inner);
                float chip=step(.16,abs(frac(i.bevel.y*29.0+turn*.47)-.5));
                scene=lerp(scene,fixed3(.84,.90,.93),bevel*(.08+.17*chip));
                return fixed4(scene,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
