using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using SoftReferenceableAssets;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // An explicit structural and visual projection: no source MonoBehaviour or source ZNetView is instantiated.
    internal static class DreamGeometry
    {
        private static readonly HashSet<string> Content = new HashSet<string>
        { "Character", "Humanoid", "MonsterAI", "AnimalAI", "CreatureSpawner", "SpawnArea", "SpawnSystem",
          "Container", "Pickable", "PickableItem", "ItemDrop", "Vegvisir", "Destructible", "MineRock", "MineRock5",
          "DropOnDestroyed", "TreeBase", "TreeLog", "Door", "Trap", "RandomSpawn", "RandomObject", "DungeonGenerator" };
        internal static bool IsContent(string type) => Content.Contains(type);
        internal static GameObject Project(Transform source, Transform parent, bool allowVegvisir = false, bool decoration = false, bool solid = true, bool restored = false)
        {
            var renderers=new Dictionary<Renderer,Renderer>();
            var transforms=new Dictionary<Transform,Transform>();
            var particles=new Dictionary<ParticleSystem,ParticleSystem>();
            GameObject Copy(Transform original, Transform into, bool root)
            {
                if(!root && !original.gameObject.activeSelf) return null;
                if(decoration && original.name.Equals("viewblock", StringComparison.OrdinalIgnoreCase)) return null;
                if(restored ? !DreamRoomProjection.Include(original,root)
                    : original.GetComponents<MonoBehaviour>().Any(c=>c && Content.Contains(c.GetType().Name)
                    && !(allowVegvisir && c is Vegvisir)
                    && !(decoration && (c is TreeBase || c is Destructible || c is DropOnDestroyed)))) return null;
                var result=new GameObject(original.name); result.SetActive(false);
                result.layer=LayerMask.NameToLayer("piece"); result.transform.SetParent(into,false);
                result.transform.localPosition=root?Vector3.zero:original.localPosition;
                result.transform.localRotation=root?Quaternion.identity:original.localRotation;
                result.transform.localScale=original.localScale; transforms[original]=result.transform;
                var mesh=original.GetComponent<MeshFilter>();
                if(mesh && mesh.sharedMesh) result.AddComponent<MeshFilter>().sharedMesh=mesh.sharedMesh;
                var renderer=original.GetComponent<MeshRenderer>();
                if(renderer && mesh)
                {
                    var clone=result.AddComponent<MeshRenderer>(); clone.sharedMaterials=renderer.sharedMaterials;
                    clone.shadowCastingMode=renderer.shadowCastingMode; clone.receiveShadows=renderer.receiveShadows;
                    if(restored) clone.enabled=renderer.enabled;
                    renderers[renderer]=clone;
                }
                var sourceParticles=original.GetComponent<ParticleSystem>();
                if(sourceParticles)
                {
                    var clone=DreamParticleProjection.Copy(sourceParticles,result);
                    particles.Add(sourceParticles,clone);
                    renderers[sourceParticles.GetComponent<ParticleSystemRenderer>()]=clone.GetComponent<ParticleSystemRenderer>();
                }
                foreach(var collider in original.GetComponents<Collider>())
                {
                    if(!solid) continue;
                    if(!collider.enabled || collider.isTrigger || restored && collider.attachedRigidbody) continue;
                    Collider clone=null;
                    if(collider is BoxCollider box) {var b=result.AddComponent<BoxCollider>();b.center=box.center;b.size=box.size;clone=b;}
                    else if(collider is MeshCollider poly)
                    {
                        if(!poly.sharedMesh || poly.sharedMesh.vertexCount==0)
                            throw new InvalidOperationException("Missing structural collision mesh: "+source.name+"/"+original.name);
                        var m=result.AddComponent<MeshCollider>();m.convex=poly.convex;m.sharedMesh=poly.sharedMesh;clone=m;
                    }
                    else if(collider is SphereCollider sphere) {var s=result.AddComponent<SphereCollider>();s.center=sphere.center;s.radius=sphere.radius;clone=s;}
                    else if(collider is CapsuleCollider capsule) {var c=result.AddComponent<CapsuleCollider>();c.center=capsule.center;c.radius=capsule.radius;c.height=capsule.height;c.direction=capsule.direction;clone=c;}
                    else throw new InvalidOperationException("Unsupported structural collider: "+collider.GetType().Name);
                    clone.sharedMaterial=collider.sharedMaterial;
                }
                var light=original.GetComponent<Light>();
                if(light) {var l=result.AddComponent<Light>();l.type=light.type;l.color=light.color;l.intensity=light.intensity;l.range=light.range;l.shadows=light.shadows;
                    if(restored) {l.enabled=light.enabled;l.spotAngle=light.spotAngle;l.innerSpotAngle=light.innerSpotAngle;
                        l.renderMode=light.renderMode;l.cullingMask=light.cullingMask;l.bounceIntensity=light.bounceIntensity;
                        l.shadowStrength=light.shadowStrength;l.shadowBias=light.shadowBias;l.shadowNormalBias=light.shadowNormalBias;}
                }
                foreach(Transform child in original) Copy(child,result.transform,false);
                result.SetActive(true); return result;
            }
            var root=Copy(source,parent,true);
            if(!root) throw new InvalidOperationException("Unsafe geometry root: "+source.name);
            foreach(var original in source.GetComponentsInChildren<LODGroup>(true))
            {
                if(!transforms.TryGetValue(original.transform,out var target)) continue;
                var lods=original.GetLODs().Select(l=>new LOD(l.screenRelativeTransitionHeight,
                    l.renderers.Where(r=>r && renderers.ContainsKey(r)).Select(r=>renderers[r]).ToArray()) {fadeTransitionWidth=restored?l.fadeTransitionWidth:0}).ToArray();
                var group=target.gameObject.AddComponent<LODGroup>(); group.SetLODs(lods);group.RecalculateBounds();
                if(restored) {group.fadeMode=original.fadeMode;group.animateCrossFading=original.animateCrossFading;
                    group.localReferencePoint=original.localReferencePoint;group.size=original.size;group.enabled=original.enabled;}
            }
            DreamParticleProjection.Remap(particles,transforms);
            return root;
        }
        // Construction integrity, not a physics traversal test. Missing collision
        // assets must never be accepted merely because the template has other walls.
        internal static int RequireColliders(GameObject root, bool active = false)
        {
            var colliders=root.GetComponentsInChildren<Collider>(true);
            if(colliders.Length==0) throw new InvalidOperationException("No structural colliders: "+root.name);
            foreach(var collider in colliders)
            {
                if(!collider || !collider.enabled || collider.isTrigger || collider is MeshCollider mesh && (!mesh.sharedMesh || mesh.sharedMesh.vertexCount==0))
                    throw new InvalidOperationException("Invalid structural collider: "+root.name+"/"+(collider?collider.name:"missing"));
                if(active)
                {
                    DreamPoint size=collider.bounds.size,center=collider.bounds.center;
                    if(!collider.gameObject.activeInHierarchy || !size.Finite || !center.Finite || size.x*size.x+size.y*size.y+size.z*size.z<.000001f)
                        throw new InvalidOperationException("Structural collider was not created in physics: "+root.name+"/"+collider.name);
                }
            }
            return colliders.Length;
        }
    }
    internal sealed class DreamRoomCatalog : IDisposable
    {
        internal static DreamRoomCatalog Current { get; private set; }
        private readonly ManualLogSource log;
        private readonly Dictionary<string,SoftReference<GameObject>> references=new Dictionary<string,SoftReference<GameObject>>();
        private readonly Dictionary<string,GameObject> geometry=new Dictionary<string,GameObject>();
        private readonly Dictionary<string,int> colliderCounts=new Dictionary<string,int>();
        private GameObject container;
        private bool requested, failed;
        private float deadline;
        private long loadStarted;
        private int polledFrame = -1;
        private int completedFrame = -2;
        internal double LoadWaitMs {get;private set;}
        internal double PreparationMs {get;private set;}
        internal double TotalMs {get;private set;}
        internal double WorstFrameMs {get;private set;}
        internal bool Ready { get; private set; }
        internal string FailureReason { get; private set; }
        internal GameObject Vegvisir { get; private set; }
        internal GameObject Adapter { get; private set; }
        internal DreamRoomCatalog(ManualLogSource log) {this.log=log;Current=this;}
        private readonly List<(DreamRoomDefinition definition,int version)> pending=new List<(DreamRoomDefinition,int)>();
        private int prepared;
        private static string Key(string id,int version)=>version+":"+id;
        internal static bool LegacyProjection(int catalog)=>catalog==1;
        internal void Poll()
        {
            if (requested && !failed && (!Ready || Time.frameCount == completedFrame+1))
                WorstFrameMs=Math.Max(WorstFrameMs,Time.unscaledDeltaTime*1000d);
            if(Ready || failed || !DungeonDB.instance || polledFrame == Time.frameCount) return;
            polledFrame = Time.frameCount;
            try
            {
                if(!requested)
                {
                    var rooms=DungeonDB.GetRooms();
                    if(rooms.Count==0) return;
                    loadStarted=Stopwatch.GetTimestamp();
                    pending.AddRange(DreamCatalogData.Legacy.Rooms.Concat(DreamCatalogData.Legacy.EndCaps).Select(d=>(d,1)));
                    pending.AddRange(DreamCatalogData.Current.Rooms.Concat(DreamEndCaps.Catalog).Select(d=>(d,2)));
                    foreach(var def in pending.Select(p=>p.definition).GroupBy(d=>d.id).Select(g=>g.First()))
                    {
                        var data=rooms.SingleOrDefault(r=>SoftReferenceName<SoftReference<GameObject>>.Get(r.m_prefab)==def.prefab)
                            ?? throw new InvalidOperationException("Missing allowlisted room: "+def.id);
                        var reference=data.m_prefab; reference.LoadAsync(); references.Add(def.id,reference);
                    }
                    requested=true;deadline=Time.realtimeSinceStartup+DreamSettings.TransitionTimeout;
                }
                if(references.Values.Any(r=>!r.IsLoaded))
                {
                    if(Time.realtimeSinceStartup>deadline) throw new InvalidOperationException("Native room SoftReference load timed out.");
                    return;
                }
                if(!container)
                {
                    LoadWaitMs=(Stopwatch.GetTimestamp()-loadStarted)*1000d/Stopwatch.Frequency;
                    container=new GameObject("UtilitySorcery Dream geometry catalog"); container.SetActive(false);
                    UnityEngine.Object.DontDestroyOnLoad(container);
                }
                long preparing=Stopwatch.GetTimestamp();
                var budget = new DreamFrameBudget(true);
                while(prepared<pending.Count)
                {
                    var work=pending[prepared];var def=work.definition;
                    var source=references[def.id].Asset;
                    if(!source) throw new InvalidOperationException("Loaded native room asset unavailable: "+def.id);
                    var room=source.GetComponent<Room>();
                    if(!room || ((def.kind==DreamRoomKind.EndCap)!=room.m_endCap) || room.m_size.x!=def.size.x || room.m_size.y!=def.size.y || room.m_size.z!=def.size.z
                        || (room.m_theme & def.theme)==0)
                        throw new InvalidOperationException("Native room metadata changed: "+def.id);
                    var ports=room.GetConnections().OrderBy(c=>c.name,StringComparer.Ordinal).ToArray();
                    if(ports.Length!=def.ports.Length) throw new InvalidOperationException("Native room ports changed: "+def.id);
                    for(int p=0;p<ports.Length;p++)
                    {
                        var point=source.transform.InverseTransformPoint(ports[p].transform.position);
                        var inward=source.transform.InverseTransformDirection(ports[p].transform.forward);
                        if(Vector3.Distance(point,def.ports[p].point)>.02f || Vector3.Dot(-inward,DreamFloorPlanner.Direction(def.ports[p].outward))<.999f
                            || ports[p].m_type!=def.ports[p].type) throw new InvalidOperationException("Native portal changed: "+def.id);
                    }
                    var clean=DreamGeometry.Project(source.transform,container.transform,restored:!LegacyProjection(work.version));
                    colliderCounts.Add(Key(def.id,work.version),DreamGeometry.RequireColliders(clean));
                    geometry.Add(Key(def.id,work.version),clean);prepared++;
                    if(DreamPreparationProfile.Enabled) log.LogInfo("[DreamProjection] projection="+work.version+" id="+def.id
                        +" objects="+clean.GetComponentsInChildren<Transform>(true).Length+" meshes="+clean.GetComponentsInChildren<MeshRenderer>(true).Length
                        +" colliders="+clean.GetComponentsInChildren<Collider>(true).Length+" lights="+clean.GetComponentsInChildren<Light>(true).Length);
                    if (budget.Exhausted)
                    {
                        PreparationMs+=(Stopwatch.GetTimestamp()-preparing)*1000d/Stopwatch.Frequency;
                        return;
                    }
                }
                var veg=Jotunn.Managers.PrefabManager.Instance.GetPrefab("Vegvisir_Bonemass");
                if(!veg) throw new InvalidOperationException("Native Vegvisir_Bonemass prefab unavailable.");
                Vegvisir=DreamExitPresentation.Rune(DreamGeometry.Project(veg.transform,container.transform,true),container.transform);
                Adapter=DreamRoom.CreateAdapter(container.transform);
                DreamGeometry.RequireColliders(Vegvisir);DreamGeometry.RequireColliders(Adapter);
                PreparationMs+=(Stopwatch.GetTimestamp()-preparing)*1000d/Stopwatch.Frequency;
                TotalMs=DreamLoadProfile.Elapsed(loadStarted);
                completedFrame=Time.frameCount;
                Ready=true;log.LogInfo("[DreamFloor] Loaded "+DreamCatalogData.Current.Rooms.Length+" native room templates ("+DreamFloorPlanner.Catalog.Length+" for new floors) and "+DreamEndCaps.Catalog.Length+" native endcaps; geometry catalog "+DreamFloorPlanner.CatalogVersion+" ready (historical v1 retained).");
                if (DreamPreparationProfile.Enabled) log.LogInfo("[DreamCatalog] templates="+prepared+" load_wait_ms="+DreamLoadProfile.Number(LoadWaitMs)
                    +" prepare_work_ms="+DreamLoadProfile.Number(PreparationMs)+" total_ms="+DreamLoadProfile.Number(DreamLoadProfile.Elapsed(loadStarted)));
            }
            catch(Exception error) {failed=true;FailureReason=error.Message;log.LogError("[DreamFloor] Catalog unavailable; entry stays closed: "+error);}
        }
        internal GameObject Instantiate(string id,Transform parent,int version)
        {
            var key=Key(id,LegacyProjection(version)?1:2);
            if(!Ready || !geometry.TryGetValue(key,out var template) || !template)
                throw new InvalidOperationException("Native room template unavailable: "+key+"; "+FailureReason);
            var model=UnityEngine.Object.Instantiate(template,parent,false);
            try
            {
                if(!model)
                    throw new InvalidOperationException("Incomplete native room collision geometry: "+key);
                return model;
            }
            catch {if(model) {model.SetActive(false);UnityEngine.Object.Destroy(model);}throw;}
        }
#if DREAM_DIAGNOSTICS
        // Explicit diagnostics only; ordinary instantiation trusts validated templates.
        internal void ValidateInstance(GameObject model, string id, int version)
        {
            if (DreamGeometry.RequireColliders(model) != colliderCounts[Key(id,LegacyProjection(version)?1:2)])
                throw new InvalidOperationException("Incomplete native room collision geometry: "+id);
        }
#endif
        public void Dispose()
        {
            if(container) UnityEngine.Object.Destroy(container);
            foreach(var reference in references.Values) reference.Release();
            references.Clear();geometry.Clear();colliderCounts.Clear();if(Current==this)Current=null;
        }
    }
}
