Shader "UtilitySorcery/ClairvoyanceDepth"
{
    Properties
    {
        _MainTex ("Creature classification mask", 2D) = "white" {}
        _DiagnosticAlpha ("Diagnostic opacity", Range(0,1)) = 0.65
        [HideInInspector] _StyleRevision ("Style revision", Float) = 8
        [HideInInspector] _ModifiedCreature ("Modified creature classification", Float) = 0
        [HideInInspector] _SpecialArt ("Resolve angular artwork", Float) = 0
        [HideInInspector] _HasModified ("Angular artwork present", Float) = 0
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
        _HiddenJitterPixels ("Hidden distortion radius at 1080p", Float) = 5
        _HiddenPulseAmount ("Hidden pulse amount", Range(0,1)) = 0.16
        _HiddenTremorHz ("Hidden tremor frequency", Float) = 1.1
        _HiddenOutlineBlurPixels ("Hidden outline blur at 1080p", Float) = 1.65
        _HiddenBlurMix ("Hidden outline blur blend", Range(0,1)) = 0.48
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
            float _DiagnosticAlpha, _ShowClassification, _EffectStrength, _ModifiedCreature;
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
                // Reserve disjoint alpha intervals for modified visible/hidden
                // fragments. Keep ordinary revision-6 encoding exactly intact.
                if (_ModifiedCreature > 0.5)
                    return fixed4(_FactionTint.rgb, (hidden ? 216.0/255.0 : 176.0/255.0) + alpha*0.5);
                return fixed4(_FactionTint.rgb, hidden ? (128.0/255.0) + alpha : (32.0/255.0) + alpha);
            }
            ENDCG
        }
        // First resolve the stationary hidden artwork into a separate,
        // premultiplied texture. Coverage is measured against the ENTIRE
        // creature mask, so the wall crossing never creates an outline.
        Pass
        {
            Name "HIDDEN_STYLE"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _HiddenFeatherPixels, _EffectStrength, _HiddenOutline, _OutlineBacking, _SpecialArt;
            float4 _RuneTint;

            float Covered(float4 m) { return step(0.10, m.a); }
            float Modified(float4 m) { return step(0.68, m.a); }
            float Hidden(float4 m) { return Modified(m)>0.5 ? step(0.84,m.a) : step(0.5,m.a); }
            float Matching(float4 m) { return 1.0-abs(Modified(m)-step(0.5,_SpecialArt)); }
            float HiddenAlpha(float4 m)
            {
                float a = Modified(m)>0.5 ? 2.0*(m.a-216.0/255.0) : m.a-128.0/255.0;
                return Hidden(m)*Matching(m)*max(0.0,a);
            }
            float4 Fill(float4 m)
            {
                float a = HiddenAlpha(m);
                return float4(m.rgb*a,a);
            }
            float Signal(float4 m)
            {
                float fade = saturate(_EffectStrength);
                float depth = saturate(HiddenAlpha(m)/max(0.0001,0.12*fade));
                return Hidden(m)*Matching(m)*fade*_HiddenOutline*sqrt(depth);
            }
            float4 frag(v2f_img i) : SV_Target
            {
                float4 center = tex2D(_MainTex,i.uv);
                if (Covered(center)>0.5 && (Hidden(center)<0.5 || Matching(center)<0.5)) return 0.0;
                float2 d = abs(_MainTex_TexelSize.xy)*_HiddenFeatherPixels;
                float4 a=tex2D(_MainTex,i.uv+float2(d.x,0));
                float4 b=tex2D(_MainTex,i.uv-float2(d.x,0));
                float4 c=tex2D(_MainTex,i.uv+float2(0,d.y));
                float4 e=tex2D(_MainTex,i.uv-float2(0,d.y));
                float4 f=tex2D(_MainTex,i.uv+d);
                float4 g=tex2D(_MainTex,i.uv-d);
                float4 h=tex2D(_MainTex,i.uv+float2(d.x,-d.y));
                float4 j=tex2D(_MainTex,i.uv+float2(-d.x,d.y));
                float coverage=(2.0*(Covered(a)+Covered(b)+Covered(c)+Covered(e))
                    +Covered(f)+Covered(g)+Covered(h)+Covered(j))/12.0;
                float4 fill=(Fill(center)*4.0+(Fill(a)+Fill(b)+Fill(c)+Fill(e))*2.0
                    +Fill(f)+Fill(g)+Fill(h)+Fill(j))/16.0;
                float edge;
                float3 color;
                if (Hidden(center)>0.5)
                {
                    edge=saturate((1.0-coverage)*lerp(2.5,4.0,step(0.5,_SpecialArt)))*Signal(center);
                    color=_RuneTint.rgb;
                }
                else
                {
                    float nearby=max(max(max(Signal(a),Signal(b)),max(Signal(c),Signal(e))),
                        max(max(Signal(f),Signal(g)),max(Signal(h),Signal(j))));
                    edge=saturate(coverage*2.0)*nearby*_OutlineBacking;
                    color=_RuneTint.rgb*0.12;
                }
                edge=saturate(edge);
                return float4(color*edge+fill.rgb*(1.0-edge),edge+fill.a*(1.0-edge));
            }
            ENDCG
        }
        // Warp the already resolved hidden artwork, NOT the encoded class
        // mask. Bilinear filtering is safe on premultiplied RGBA. Exposed
        // creature fill stays stationary; only the modified visible edge fragments move.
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
            sampler2D _MainTex, _UtilitySorceryClairvoyanceHiddenStyle, _UtilitySorceryClairvoyanceModifiedStyle;
            float4 _MainTex_TexelSize;
            float _ShowClassification, _HiddenFeatherPixels, _EffectStrength;
            float4 _RuneTint;
            float _VisibleOutline, _OutlineBacking;
            float _HiddenJitterPixels, _HiddenPulseAmount, _HiddenTremorHz;
            float _HiddenOutlineBlurPixels, _HiddenBlurMix, _StyleTime, _HasModified;

            float Covered(float4 m) { return step(0.10,m.a); }
            float Modified(float4 m) { return step(0.68,m.a); }
            float Hidden(float4 m) { return Modified(m)>0.5 ? step(0.84,m.a) : step(0.5,m.a); }
            float Visible(float4 m) { return Covered(m)*(1.0-Hidden(m)); }

            float Triangle(float v) { return 1.0-4.0*abs(frac(v)-0.5); }
            float4 AngularArt(float2 uv)
            {
                // Piecewise-linear teeth with crisp corners, not sine waves.
                // Discrete coherent steps at a modest rate, no random flashing.
                float2 texel=abs(_MainTex_TexelSize.xy);
                float scale=clamp(_MainTex_TexelSize.w/1080.0,0.7,2.0);
                float2 px=uv/texel/scale;
                float t=floor(_StyleTime*8.0*_HiddenTremorHz)/8.0;
                float2 jagged=float2(Triangle(px.y/19.0+t*1.1+Triangle(px.x/51.0)*0.18),
                    Triangle(px.x/25.0-t*0.86+Triangle(px.y/47.0)*0.2));
                float2 shifted=uv+jagged*texel*scale*_HiddenJitterPixels*1.3;
                // No soft blur or smooth brightness pulse for the angry edge.
                return tex2D(_UtilitySorceryClairvoyanceModifiedStyle,saturate(shifted));
            }

            // The visible rim uses the same point mask, but is resolved
            // separately from the hidden artwork. Do not sample or distort
            // scene RGB or the original exposed faction fill.
            float ModifiedVisible(float4 m) { return Modified(m)*Visible(m); }
            float2 VisiblePixels(float2 uv)
            {
                float scale=clamp(_MainTex_TexelSize.w/1080.0,0.7,2.0);
                return uv/abs(_MainTex_TexelSize.xy)/scale;
            }
            float VisibleStep()
            {
                return floor(_StyleTime*5.0*_HiddenTremorHz);
            }
            float VisiblePhase(float2 px, float tick)
            {
                // Short coherent diagonal segments, not pixel noise. Each
                // segment changes at a different phase of the same low-rate step.
                float strip=floor((px.x+px.y*0.67)/12.0);
                float band=floor((px.y-px.x*0.37)/27.0);
                return frac(strip*0.37+band*0.19+tick*0.153);
            }
            float VisibleSegment(float2 uv)
            {
                float phase=VisiblePhase(VisiblePixels(uv),VisibleStep());
                float amount=saturate(_HiddenJitterPixels/5.0);
                // Keep a faint stationary keyline and relax segmentation when
                // ReduceScreenEffects lowers the shared motion amplitude.
                return lerp(1.0,lerp(0.28,1.0,step(0.25,phase)),amount);
            }
            float VisibleAngularRim(float2 uv,float visibleSignal)
            {
                float2 texel=abs(_MainTex_TexelSize.xy);
                float scale=clamp(_MainTex_TexelSize.w/1080.0,0.7,2.0);
                float2 px=VisiblePixels(uv);
                float tick=VisibleStep();
                float phase=VisiblePhase(px,tick);
                float t=tick/5.0;
                float reach=0.12+0.88*(0.5+0.5*Triangle(phase+t*0.23));
                float2 teeth=float2(Triangle(px.y/15.0+t*0.91+Triangle(px.x/43.0)*0.22),
                    Triangle(px.x/19.0-t*0.78+Triangle(px.y/39.0)*0.19));
                float2 shifted=saturate(uv+teeth*texel*scale*_HiddenJitterPixels*1.35*reach);
                float4 source=tex2D(_MainTex,shifted);
                // One additional lookup in empty screen space, four more only
                // beside a modified EXPOSED silhouette. No additional RT/pass.
                if (ModifiedVisible(source)<0.5) return 0.0;
                float2 d=texel*scale*_HiddenFeatherPixels;
                float coverage=(Covered(tex2D(_MainTex,saturate(shifted+float2(d.x,0))))
                    +Covered(tex2D(_MainTex,saturate(shifted-float2(d.x,0))))
                    +Covered(tex2D(_MainTex,saturate(shifted+float2(0,d.y))))
                    +Covered(tex2D(_MainTex,saturate(shifted-float2(0,d.y)))))*0.25;
                // Coverage is from the union of both visible and hidden
                // geometry. A wall's depth boundary is not a silhouette edge.
                float edge=saturate((1.0-coverage)*4.0);
                float cut=lerp(0.18,1.0,step(0.25,phase));
                return saturate(visibleSignal*1.25)*edge*cut;
            }

            float2 Distortion(float2 uv)
            {
                // Two moving waves, plus brief coherent kicks. Work in
                // height-normalized coordinates to avoid stretching the
                // waveform horizontally on widescreen monitors.
                float2 q=uv*float2(_MainTex_TexelSize.z/max(1.0,_MainTex_TexelSize.w),1.0)*38.0;
                float t=_StyleTime*_HiddenTremorHz*6.2831853;
                float kick=pow(saturate(sin(t*0.47+q.y*0.13)),6.0);
                float2 wave=float2(
                    sin(q.y*0.85-t+0.9*sin(q.x*0.31+t*0.4)),
                    cos(q.x*0.73+t*0.61+0.7*sin(q.y*0.44-t*0.36)));
                float2 fine=float2(sin(q.y*2.4+t*1.37),cos(q.x*1.8-t*1.15));
                float2 v=wave*0.64+fine*0.17+float2(kick*0.42,-kick*0.24);
                return v/max(1.0,length(v))*_HiddenJitterPixels;
            }

            float4 HiddenArt(float2 uv)
            {
                // Same size/orientation as the class mask, explicitly clamp
                // off-screen samples so the effect never wraps at the edge.
                float2 texel=abs(_MainTex_TexelSize.xy);
                float scale=clamp(_MainTex_TexelSize.w/1080.0,0.7,2.0);
                float2 shifted=uv+Distortion(uv)*texel*scale;
                float2 d=texel*_HiddenOutlineBlurPixels*scale;
                float4 core=tex2D(_UtilitySorceryClairvoyanceHiddenStyle,saturate(shifted));
                float4 blur=(tex2D(_UtilitySorceryClairvoyanceHiddenStyle,saturate(shifted+float2(d.x,0)))
                    +tex2D(_UtilitySorceryClairvoyanceHiddenStyle,saturate(shifted-float2(d.x,0)))
                    +tex2D(_UtilitySorceryClairvoyanceHiddenStyle,saturate(shifted+float2(0,d.y)))
                    +tex2D(_UtilitySorceryClairvoyanceHiddenStyle,saturate(shifted-float2(0,d.y))))*0.25;
                float4 art=lerp(core,blur,_HiddenBlurMix);
                float pulse=1.0+_HiddenPulseAmount*sin(_StyleTime*2.8+uv.x*17.0+uv.y*13.0);
                // Preserve the RGB/alpha ratio even at the alpha ceiling.
                return art*min(pulse,1.0/max(0.00001,art.a));
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float4 center=tex2D(_MainTex,i.uv);
                if (_ShowClassification>0.5) return center;
                float2 d=abs(_MainTex_TexelSize.xy)*_HiddenFeatherPixels;
                float4 a=tex2D(_MainTex,i.uv+float2(d.x,0));
                float4 b=tex2D(_MainTex,i.uv-float2(d.x,0));
                float4 c=tex2D(_MainTex,i.uv+float2(0,d.y));
                float4 e=tex2D(_MainTex,i.uv-float2(0,d.y));
                float4 f=tex2D(_MainTex,i.uv+d);
                float4 g=tex2D(_MainTex,i.uv-d);
                float4 h=tex2D(_MainTex,i.uv+float2(d.x,-d.y));
                float4 j=tex2D(_MainTex,i.uv+float2(-d.x,d.y));
                float coverage=(2.0*(Covered(a)+Covered(b)+Covered(c)+Covered(e))
                    +Covered(f)+Covered(g)+Covered(h)+Covered(j))/12.0;
                float visibleSignal=saturate(_EffectStrength)*_VisibleOutline;
                if (Visible(center)>0.5)
                {
                    float special=Modified(center);
                    float fill=max(0.0,special>0.5 ? 2.0*(center.a-176.0/255.0) : center.a-32.0/255.0);
                    float edge=saturate((1.0-coverage)*lerp(2.5,4.0,special))*visibleSignal;
                    // The native fill is unchanged even on the missing pieces
                    // of the anomalous, fragmented stationary keyline.
                    if (special>0.5) edge*=VisibleSegment(i.uv);
                    float alpha=edge+fill*(1.0-edge);
                    return float4((_RuneTint.rgb*edge+center.rgb*fill*(1.0-edge))/max(alpha,0.00001),alpha);
                }

                float4 art=HiddenArt(i.uv);
                if (_HasModified>0.5)
                {
                    float4 angular=AngularArt(i.uv);
                    // Composite isolated premultiplied layers, so soft nearby
                    // outlines never become angular and vice versa.
                    art=angular+art*(1.0-angular.a);
                }
                // Preserve the static outside backing for exposed geometry.
                // Hidden artwork may drift into empty space but never onto
                // exposed creature pixels; the original class mask is intact.
                if (Covered(center)<0.5)
                {
                    float nearby=max(max(max(Visible(a),Visible(b)),max(Visible(c),Visible(e))),
                        max(max(Visible(f),Visible(g)),max(Visible(h),Visible(j))));
                    float backing=saturate(coverage*2.0)*nearby*visibleSignal*_OutlineBacking;
                    art=float4(_RuneTint.rgb*0.12*backing+art.rgb*(1.0-backing),
                        backing+art.a*(1.0-backing));
                    if (_HasModified>0.5)
                    {
                        // Only empty pixels may receive detached visible rim
                        // fragments. Never draw them on another creature or
                        // its hidden/visible body; normal visible fill is intact.
                        float rim=VisibleAngularRim(i.uv,visibleSignal);
                        art=float4(_RuneTint.rgb*rim+art.rgb*(1.0-rim),rim+art.a*(1.0-rim));
                    }
                }
                return float4(art.rgb/max(art.a,0.00001),saturate(art.a));
            }
            ENDCG
        }
    }
    Fallback Off
}
