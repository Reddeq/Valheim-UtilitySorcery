using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // One local, reusable light per floor. Move only after the old cue fades out.
    internal sealed class DreamGuidanceLight : IDisposable
    {
        internal sealed class FadeState
        {
            internal int Current=-1;
            internal float Fade;
            internal void Advance(int selected,float seconds)
            {
                if(seconds<=0 || float.IsNaN(seconds) || float.IsInfinity(seconds))return;
                if(Current!=selected)
                {
                    float remaining=Fade*.4f;
                    if(seconds<remaining){Fade-=seconds/.4f;return;}
                    seconds-=remaining;Fade=0;
                    Current=selected;
                }
                Fade=Current<0?0:Math.Min(1,Fade+seconds/.4f);
            }
        }
        private GameObject root;
        private Light light;
        private readonly FadeState state=new FadeState();
        internal const float PeakIntensity=1.5f,Range=2.5f;
        private int reportedTarget=-2,reports;
        internal DreamGuidanceLight(Transform parent)
        {
            try
            {
                root=new GameObject("Dream exit guidance light");root.SetActive(false);root.transform.SetParent(parent,false);
                light=root.AddComponent<Light>();light.type=LightType.Point;light.range=Range;light.cullingMask=~0;
                light.color=new Color(1,.86f,.64f);light.useColorTemperature=false;
                light.shadows=LightShadows.None;light.renderMode=LightRenderMode.ForcePixel;light.bounceIntensity=0;
                light.intensity=0;light.enabled=false;root.SetActive(true);
            }
            catch {Dispose();throw;}
        }
        internal static DreamPoint Position(DreamPoint center,float height,DreamPoint normal,bool fromA)
            =>DreamFloorPlanner.Add(DreamFloorPlanner.Add(center,DreamFloorPlanner.P(0,-height/2+.4f,0)),
                DreamFloorPlanner.P(normal.x*(fromA?.25f:-.25f),0,normal.z*(fromA?.25f:-.25f)));
        internal void Tick(int selected,DreamPoint position,float seconds)
        {
            state.Advance(selected,seconds);
            if(state.Current==selected && selected>=0)root.transform.localPosition=position;
            light.intensity=PeakIntensity*DreamVeilSurface.Smooth(state.Fade);light.enabled=state.Fade>0;
            // Bounded state diagnostics, never a per-frame log or scene scan.
            if(reports<8 && reportedTarget!=state.Current && (state.Current<0 && state.Fade==0 || state.Fade==1))
            {reportedTarget=state.Current;reports++;Debug.Log("[DreamGuidance] "+Describe());}
        }
        internal string Describe()=>"target="+state.Current+" enabled="+(light && light.enabled)
            +" active="+(root && root.activeInHierarchy)+" intensity="+(light?light.intensity:0)
            +" range="+(light?light.range:0)+" position="+(root?root.transform.position.ToString("F2"):"none")
            +" mask="+(light?light.cullingMask:0);
        public void Dispose(){if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}}
    }
}
