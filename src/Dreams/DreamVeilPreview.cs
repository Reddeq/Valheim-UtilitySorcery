using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Explicit showroom diagnostics, sharing the shipped renderer. No run, tracking,
    // interaction, collider or network state is involved in preview/dissolve.
    internal sealed class DreamVeilPreview : MonoBehaviour
    {
        private sealed class Entry
        {
            internal DreamVeilRenderer Owner;
            internal DreamVeilRenderer.Instance Fog;
        }
        private readonly List<Entry> entries=new List<Entry>();
        private readonly List<DreamVeilRenderer> owners=new List<DreamVeilRenderer>();
        private readonly List<GameObject> roots=new List<GameObject>();
        private readonly Plane[] frustum=new Plane[6];
        private Material material;
        private Mesh glowMesh;
        private Mesh maskBackground;
        private DreamVeilCloudBatch maskBatch;
        private Transform maskPlane;
        private DreamRoomDefinition definition;
        private string mode;
        private float fade=1;
        private bool dissolving;
        internal void Prepare(DreamRoomDefinition definition,string mode,ManualLogSource log)
        {
            this.definition=definition;this.mode=mode;
            var native=Canvas.GetDefaultCanvasMaterial();
            if(!native || !native.shader || !native.shader.isSupported || !native.HasProperty("_MainTex") || !native.HasProperty("_Color"))
                throw new InvalidOperationException("Dream veil preview transparent shader unavailable.");
            material=new Material(native) {mainTexture=Texture2D.whiteTexture,color=Color.white,renderQueue=3000};
            material.SetInt("unity_GUIZTestMode",(int)CompareFunction.LessEqual);
            material.DisableKeyword("UNITY_UI_CLIP_RECT");material.DisableKeyword("UNITY_UI_ALPHACLIP");
            if(mode!="mask")glowMesh=DreamNavigationEffects.FloorGlow();
            Build();
            log.LogInfo("[DreamVeil] Showroom mode="+mode+" template="+definition.id+" shader="+material.shader.name
                +" fog_instances="+entries.Count+" clouds_per_portal="+(mode=="mask"?1:mode=="old"?0:DreamVeilSettings.Current.CloudCount)
                +" shared_materials="+(mode=="old"?1:2)
                +"; compare: left=old half-width, right=new half-width; old/new: full native width.");
        }
        private void Build()
        {
            if(mode=="mask"){BuildMaskSample();return;}
            float maxWidth=0,maxHeight=0;
            foreach(var port in definition.ports){maxWidth=Math.Max(maxWidth,port.width);maxHeight=Math.Max(maxHeight,port.height);}
            if(mode=="old" || mode=="compare")owners.Add(new DreamVeilRenderer(material,DreamVeilSettings.Current,maxWidth,maxHeight,layered:true));
            if(mode!="old")owners.Add(new DreamVeilRenderer(material,DreamVeilSettings.Current,maxWidth,maxHeight));
            // A gallery cap is still a cap; do not bring its unwanted fog back.
            if(definition.kind==DreamRoomKind.EndCap)return;
            foreach(var port in definition.ports)
            {
                if(!port.connectable)continue;
                var root=new GameObject("Dream veil showroom port");root.transform.SetParent(transform,false);roots.Add(root);
                root.transform.localPosition=DreamFloorPlanner.Add(port.point,DreamFloorPlanner.P(0,port.height/2,0));
                root.transform.localRotation=Quaternion.Euler(0,port.outward*90,0);
                foreach(var owner in owners)
                {
                    var holder=new GameObject("Dream veil preview sample");holder.transform.SetParent(root.transform,false);
                    if(mode=="compare")holder.transform.localPosition=new Vector3((owner.Layered?-1:1)*port.width/4,0,0);
                    entries.Add(new Entry {Owner=owner,Fog=owner.Create(holder.transform,mode=="compare"?port.width/2:port.width,port.height)});
                }
                var glow=DreamVeilRenderer.Surface(root.transform,"Preview guidance",glowMesh,material);
                glow.transform.localPosition=new Vector3(0,-port.height/2+.04f,0);
                glow.transform.localScale=new Vector3(Math.Max(.1f,port.width-.06f)*.9f,1,.75f);
                var properties=new MaterialPropertyBlock();properties.SetColor("_Color",new Color(.76f,.74f,.66f,.085f));glow.SetPropertyBlock(properties);
            }
        }
        private void BuildMaskSample()
        {
            var camera=Utils.GetMainCamera();if(!camera)throw new InvalidOperationException("Dream veil diagnostic camera unavailable.");
            var root=new GameObject("Dream veil isolated mask sample");root.transform.SetParent(transform,false);roots.Add(root);
            root.transform.SetPositionAndRotation(camera.transform.position+camera.transform.forward*2.5f,camera.transform.rotation);
            maskPlane=root.transform;
            // Deliberately draw after the world with no depth test. This fixture
            // asks only whether the cloud mask is soft; wall clipping is excluded.
            material.SetInt("unity_GUIZTestMode",(int)CompareFunction.Always);material.renderQueue=4001;
            // Keep this no-depth diagnostic as the UI baseline that the user
            // verified. Normal preview and gameplay use native soft particles.
            maskBatch=new DreamVeilCloudBatch(material,softIntersections:false);material.renderQueue=4000;
            maskBackground=new Mesh {name="Dream veil mask diagnostic background"};
            maskBackground.vertices=new[]{new Vector3(-1.1f,-1.1f,.2f),new Vector3(1.1f,-1.1f,.2f),
                new Vector3(-1.1f,1.1f,.2f),new Vector3(1.1f,1.1f,.2f)};
            maskBackground.triangles=new[]{0,2,1,1,2,3};
            maskBackground.colors=new[]{Color.white,Color.white,Color.white,Color.white};
            var background=DreamVeilRenderer.Surface(maskPlane,"Mask diagnostic background",maskBackground,material);
            var properties=new MaterialPropertyBlock();properties.SetColor("_Color",new Color(.04f,.04f,.04f,1));background.SetPropertyBlock(properties);
        }
        internal void Dissolve(){dissolving=true;}
        private void Update()
        {
            if(!DreamRoomShowroom.Current || !DreamRoomShowroom.Current.Editing)return;
            if(maskBatch!=null)
            {
                maskBatch.BeginFrame();maskBatch.AddMaskSample(maskPlane);maskBatch.EndFrame();return;
            }
            if(owners.Count>0 && !ReferenceEquals(owners[0].Settings,DreamVeilSettings.Current))
            {Release();fade=1;dissolving=false;Build();}
            if(dissolving)fade=Math.Max(0,fade-Time.unscaledDeltaTime/DreamVeilSettings.Current.dissolve);
            var camera=Utils.GetMainCamera();if(!camera)return;
            GeometryUtility.CalculateFrustumPlanes(camera,frustum);
            foreach(var owner in owners){owner.SetNearClip(camera.nearClipPlane);owner.BeginFrame(Time.realtimeSinceStartup);}
            foreach(var entry in entries)
            {
                if(fade==0)entry.Owner.Release(ref entry.Fog);
                else entry.Owner.Apply(entry.Fog,fade,camera.transform.position,frustum);
            }
            foreach(var owner in owners)owner.EndFrame();
        }
        private void Release()
        {
            maskBatch?.Dispose();maskBatch=null;maskPlane=null;
            if(maskBackground){Destroy(maskBackground);maskBackground=null;}
            foreach(var entry in entries)entry.Owner.Release(ref entry.Fog);entries.Clear();
            foreach(var root in roots)if(root){root.SetActive(false);Destroy(root);}roots.Clear();
            foreach(var owner in owners)owner.Dispose();owners.Clear();
        }
        private void OnDestroy(){Release();if(glowMesh)Destroy(glowMesh);if(material)Destroy(material);}
    }
}
