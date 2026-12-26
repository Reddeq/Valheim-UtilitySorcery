Shader "Hidden/UtilitySorcery/AnomalyPressure"
{
    Properties
    {
        _MainTex ("Scene", 2D) = "white" {}
        _Pressure ("Pressure", Float) = 0
        _Spatial ("Spatial", Float) = 0
        _HiddenCuts ("Hidden cuts", Float) = 0
        _Wave ("Wave", Float) = 0.8
        _Chromatic ("Chromatic", Float) = 0.65
        _Clock ("Clock", Float) = 0
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Pressure, _Spatial, _Wave, _Chromatic, _Clock, _HiddenCuts;

            float4 frag(v2f_img i) : SV_Target
            {
                float2 uv=i.uv;
                float2 p=uv-0.5;
                float aspect=abs(_MainTex_TexelSize.y/_MainTex_TexelSize.x);
                float2 metric=float2(p.x*aspect,p.y);
                float r=length(metric);
                float edge=smoothstep(0.06,0.65,r);
                float2 radial=metric/max(r,0.0001);
                radial.x/=max(aspect,0.001);
                float t=_Clock;
                // Discrete translations on opposite sides of oblique cuts.
                // The discontinuity itself creates the edge, with no stroke.
                if(_HiddenCuts > .5)
                {
                    float level=saturate(_Pressure);
                    float2 border=smoothstep(0.0,0.065,min(uv,1.0-uv));
                    float safe=border.x*border.y;
                    float cells=level*6.0;
                    // Every integer stage adds one cut. During mending its
                    // offset continuously retracts; no new random fracture.
                    float2 offset=float2(.032,-.016)*step(.09,metric.y+metric.x*.33)*saturate(cells)
                        +float2(-.037,.018)*step(-.19,metric.y+metric.x*.33)*saturate(cells-1)
                        +float2(.026,.036)*step(.13,metric.x-metric.y*.76)*saturate(cells-2)
                        +float2(-.032,-.024)*step(-.29,metric.x-metric.y*.76)*saturate(cells-3)
                        +float2(.032,-.036)*step(.04,metric.y-metric.x*1.42)*saturate(cells-4)
                        +float2(-.024,.033)*step(-.38,metric.y-metric.x*1.42)*saturate(cells-5);
                    offset*=(.55+.45*level)*_Wave*safe;
                    return tex2D(_MainTex,saturate(uv+offset));
                }
                // Low, rolling interference for hidden anomalies; tighter
                // asymmetric shear and pulses for spatial anomalies.
                float roll=sin(r*23.0-t*4.4+sin(metric.y*6.0+t)*0.6);
                float cross=sin(metric.y*18.0+metric.x*8.0-t*3.1);
                float shear=sin(metric.y*48.0+t*9.0+sin(metric.x*12.0-t*3.0));
                float wave=lerp(roll,0.65*roll+0.35*shear,_Spatial);
                float2 displacement=radial*wave*0.0065;
                displacement.x+=lerp(cross*0.0017,shear*0.0030,_Spatial);
                displacement.y+=sin(metric.x*16.0-t*4.1)*0.0017;
                // Keep the entire screen affected but anchor the outermost
                // texels, avoiding black borders and hard clipping at edges.
                float2 border=smoothstep(0.0,0.055,min(uv,1.0-uv));
                float safe=border.x*border.y;
                float gain=_Pressure*(0.38+0.62*edge);
                float2 warped=saturate(uv+displacement*gain*_Wave*safe);
                float2 split=radial*(0.0005+0.0026*edge)*_Pressure*_Chromatic*safe;
                float4 c=tex2D(_MainTex,warped);
                c.r=tex2D(_MainTex,saturate(warped+split)).r;
                c.b=tex2D(_MainTex,saturate(warped-split)).b;
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
