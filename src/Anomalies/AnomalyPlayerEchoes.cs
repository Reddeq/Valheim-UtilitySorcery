using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Private mesh-only player echoes. Never attach Odin's NPC controller
    // directly to a live player: it replaces materials, hides renderers and
    // suppresses lights. The genuine animated player stays fully intact.
    internal sealed class AnomalyPlayerEchoes : IDisposable
    {
        private const int Copies=5;
        private readonly Transform parent;
        private readonly ManualLogSource log;
        private readonly List<Vector3> vertices=new List<Vector3>();
        private readonly List<Vector3> normals=new List<Vector3>();
        private readonly List<Vector4> tangents=new List<Vector4>();
        private readonly List<Part> parts=new List<Part>();
        private readonly Material[] materials=new Material[Copies];
        private readonly Transform[] roots=new Transform[Copies];
        private Player owner;
        private GameObject holder;
        private float nextCapture;
        private bool valid,warned,unavailable;
        private sealed class Part
        {
            internal Renderer Source;
            internal Mesh SourceMesh,Snapshot;
            internal MeshRenderer[] Renderers=new MeshRenderer[Copies];
        }
        internal AnomalyPlayerEchoes(Transform parent,ManualLogSource log)
        {this.parent=parent;this.log=log;}
        internal static float Spread(float strength,float split)
        {
            strength=Math.Max(0f,Math.Min(1f,strength));
            split=Math.Max(0f,Math.Min(1f,split));
            return strength*(.25f+.78f*split*split);
        }
        private void Build()
        {
            var native=Canvas.GetDefaultCanvasMaterial();
            if(!native || !native.shader || !native.shader.isSupported)
                throw new InvalidOperationException("native unlit shader unavailable");
            holder=new GameObject("Private player spectral silhouettes");
            holder.SetActive(false);holder.transform.SetParent(parent,false);
            for(int i=0;i<Copies;i++)
            {
                roots[i]=new GameObject("Player echo "+i).transform;
                roots[i].SetParent(holder.transform,false);
                var m=new Material(native){name="Private spectral player echo",mainTexture=Texture2D.whiteTexture,
                    color=Color.clear,renderQueue=3002+i};
                materials[i]=m;
                m.SetInt("unity_GUIZTestMode",(int)CompareFunction.LessEqual);
                m.DisableKeyword("UNITY_UI_CLIP_RECT");m.DisableKeyword("UNITY_UI_ALPHACLIP");
            }
        }
        private static bool OwnedVisual(Transform root,Transform child,Transform mark)
        {
            for(var node=child;node;node=node.parent)
            {
                if(node==mark)return false;
                if(node==root)return true;
                if(node.GetComponent<Character>() || node.GetComponent<ItemDrop>()
                    || node.GetComponent<ZNetView>())return false;
            }
            return false;
        }
        private static Mesh SourceMesh(Renderer renderer)
        {
            if(renderer is SkinnedMeshRenderer skin)return skin.sharedMesh;
            if(renderer is MeshRenderer)
            {
                var filter=renderer.GetComponent<MeshFilter>();return filter?filter.sharedMesh:null;
            }
            return null;
        }
        private void ClearParts()
        {
            foreach(var part in parts)
            {
                foreach(var renderer in part.Renderers)
                    if(renderer){renderer.gameObject.SetActive(false);Object.Destroy(renderer.gameObject);}
                if(part.Snapshot)Object.Destroy(part.Snapshot);
            }
            parts.Clear();valid=false;
        }
        private Part CreatePart(Renderer source,Mesh mesh)
        {
            var part=new Part{Source=source,SourceMesh=mesh};
            parts.Add(part);
            if(source is SkinnedMeshRenderer)
            {part.Snapshot=new Mesh{name="Private player baked pose"};part.Snapshot.MarkDynamic();}
            for(int i=0;i<Copies;i++)
            {
                var go=new GameObject("Spectral mesh");go.layer=source.gameObject.layer;
                go.transform.SetParent(roots[i],false);
                go.AddComponent<MeshFilter>().sharedMesh=part.Snapshot?part.Snapshot:mesh;
                var r=go.AddComponent<MeshRenderer>();part.Renderers[i]=r;r.enabled=false;
                var mats=new Material[mesh.subMeshCount];
                for(int j=0;j<mats.Length;j++)mats[j]=materials[i];
                r.sharedMaterials=mats;
                r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
                r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            }
            return part;
        }
        private bool Capture(Player player)
        {
            var equipment=player.GetComponentInChildren<VisEquipment>(true);
            var body=equipment?equipment.m_bodyModel:null;
            if(!body || !body.enabled || body.forceRenderingOff || !body.gameObject.activeInHierarchy)return false;
            // Limit collection to the actual visual subtree, not the player's
            // particle systems, status effects, held network objects or Mark.
            var visual=body.transform;
            while(visual.parent && visual.parent!=player.transform)visual=visual.parent;
            if(visual.parent!=player.transform)return false;
            var mark=player.GetComponent<SorcerersMarkVisualController>()?.EffectAnchor;
            var lower=new HashSet<Renderer>();
            foreach(var group in visual.GetComponentsInChildren<LODGroup>(true))
            {
                var lods=group.GetLODs();if(lods.Length==0)continue;
                var first=new HashSet<Renderer>(lods[0].renderers);
                for(int i=1;i<lods.Length;i++)
                    foreach(var r in lods[i].renderers)if(r && !first.Contains(r))lower.Add(r);
            }
            var sources=new List<Renderer>();
            foreach(var r in visual.GetComponentsInChildren<Renderer>(false))
            {
                if(!r || !r.enabled || r.forceRenderingOff || lower.Contains(r)
                    || !OwnedVisual(visual,r.transform,mark))continue;
                var mesh=SourceMesh(r);
                if(!mesh || mesh.subMeshCount==0 || mesh.vertexCount==0)continue;
                // Reject decorative effects and malformed bounds far from
                // the body before constructing any ghost of them.
                if(r!=body && float.IsInfinity(OdinSpectralPresence.PoseScore(r.bounds,r.bounds,player.transform.position+Vector3.up)))continue;
                sources.Add(r);
            }
            if(!sources.Contains(body))return false;
            bool rebuild=sources.Count!=parts.Count;
            if(!rebuild)
                for(int i=0;i<sources.Count;i++)
                    if(parts[i].Source!=sources[i] || parts[i].SourceMesh!=SourceMesh(sources[i]))
                    {rebuild=true;break;}
            if(rebuild)
            {
                ClearParts();
                foreach(var source in sources)CreatePart(source,SourceMesh(source));
            }
            int accepted=0,skins=0,acceptedSkins=0;
            foreach(var part in parts)
            {
                var source=part.Source;
                bool ok;
                Vector3 pos=Vector3.zero,scale=Vector3.one;
                Quaternion rotation=Quaternion.identity;
                if(source is SkinnedMeshRenderer skin)
                {
                    skins++;
                    ok=OdinSpectralPresence.BakeSkinPose(skin,part.Snapshot,player.transform,
                        vertices,normals,tangents,out _,out _);
                    if(ok)
                    {
                        acceptedSkins++;
                        // Unlit white silhouettes must not inherit vertex
                        // colours from armour/skin shaders.
                        var colors=new Color32[part.Snapshot.vertexCount];
                        for(int i=0;i<colors.Length;i++)colors[i]=new Color32(255,255,255,255);
                        part.Snapshot.colors32=colors;
                    }
                }
                else
                {
                    var t=source.transform;
                    pos=player.transform.InverseTransformPoint(t.position);
                    rotation=Quaternion.Inverse(player.transform.rotation)*t.rotation;
                    var a=t.lossyScale;var b=player.transform.lossyScale;
                    scale=new Vector3(a.x/Mathf.Max(.0001f,Mathf.Abs(b.x)),
                        a.y/Mathf.Max(.0001f,Mathf.Abs(b.y)),a.z/Mathf.Max(.0001f,Mathf.Abs(b.z)));
                    var bounds=OdinSpectralPresence.WorldBounds(part.SourceMesh.bounds,t.localToWorldMatrix);
                    ok=OdinSpectralPresence.ValidPoseBounds(bounds.size,bounds.center-source.bounds.center,source.bounds.size);
                }
                if(ok)accepted++;
                foreach(var r in part.Renderers)
                {
                    r.transform.localPosition=pos;r.transform.localRotation=rotation;r.transform.localScale=scale;
                    r.enabled=ok;
                }
            }
            // Just as with Odin, do not show equipment-only or incomplete
            // copies if a modded rig cannot be safely baked.
            return OdinSpectralPresence.CompletePose(true,parts.Count,accepted,skins,acceptedSkins);
        }
        // Allocate and bake once while still hidden. The very short audible
        // glitch must not spend its first visible frame constructing proxies.
        internal void Prepare(Player player)
        {
            if(unavailable || !player || owner==player && holder)return;
            try
            {
                Reset();owner=player;
                if(!holder)Build();
                holder.SetActive(false);
                valid=Capture(player);
                nextCapture=Time.unscaledTime+.10f;
            }
            catch(Exception e)
            {
                log.LogWarning("[AnomalyEchoes] Optional player echo preparation failed: "+e.Message);
                Reset();unavailable=true;
            }
        }
        internal void Tick(Player player,float strength,float split,bool spatial=false)
        {
            if(unavailable || !player || strength<=.04f){Hide();return;}
            try
            {
                if(owner!=player){Reset();owner=player;}
                if(!holder)Build();
                float now=Time.unscaledTime;
                if(now>=nextCapture)
                {
                    nextCapture=now+(split>.4f?.12f:.18f);
                    holder.SetActive(false);
                    valid=Capture(player);
                    if(!valid && !warned){warned=true;log.LogWarning("[AnomalyEchoes] Incomplete player pose; suppressing spectral copies.");}
                }
                if(!valid){Hide();return;}
                var camera=Utils.GetMainCamera();
                if(!camera){Hide();return;}
                holder.transform.SetPositionAndRotation(player.transform.position,player.transform.rotation);
                // All pose vertices are in the player's actor space.
                holder.transform.localScale=player.transform.lossyScale;
                float spread=Spread(strength,split);
                for(int i=0;i<Copies;i++)
                {
                    float seed=i*2.399963f;
                    float side=i%2==0?1f:-1f;
                    float jitter=.66f*Mathf.Sin(now*(67f+i*7f)+seed)
                        +.34f*Mathf.Sin(now*(113f+i*9f)-seed);
                    float reveal=strength;
                    roots[i].localPosition=new Vector3(
                        spread*(side*(.35f+i*.12f)+jitter*.23f),
                        spread*(.08f+i*.045f+Mathf.Sin(now*26f+seed)*.14f),
                        spread*Mathf.Sin(seed+now*21f)*.38f);
                    roots[i].localRotation=Quaternion.Euler(jitter*4f*strength,
                        side*(3f+i*2f)*strength+jitter*8f*split,Mathf.Cos(now*31f+seed)*5f*strength);
                    float alpha=reveal*(.30f+.14f*split)*(.72f+.28f*Mathf.Abs(jitter));
                    // Alternate dark amber shadows and luminous spectral
                    // silhouettes. The true player is never hidden.
                    materials[i].color=AnomalyRiftVisual.Palette(i%2==0?new Color(1f,.80f,.42f,alpha)
                        :new Color(.26f,.16f,.10f,alpha*1.35f),spatial);
                    foreach(var part in parts)
                    {
                        int layer=part.Source.gameObject.layer;
                        var r=part.Renderers[i];
                        r.gameObject.layer=(camera.cullingMask&(1<<layer))!=0?layer:0;
                    }
                }
                holder.SetActive(true);
            }
            catch(Exception e)
            {
                log.LogWarning("[AnomalyEchoes] Optional player echoes unavailable: "+e.Message);
                Reset();unavailable=true;
            }
        }
        internal void Hide(){if(holder && holder.activeSelf)holder.SetActive(false);}
        internal void Reset(){Hide();ClearParts();owner=null;nextCapture=0f;}
        public void Dispose()
        {
            Reset();
            if(holder)Object.Destroy(holder);
            foreach(var mat in materials)if(mat)Object.Destroy(mat);
            holder=null;
        }
    }
}
