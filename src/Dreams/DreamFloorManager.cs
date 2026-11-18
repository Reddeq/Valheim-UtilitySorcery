using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamFloorManager
    {
        internal const string RunTag = SorceryZdoKeys.Dream.Run;
        internal const string FloorTag = SorceryZdoKeys.Dream.Floor;
        internal const string RevisionTag = SorceryZdoKeys.Dream.Revision;
        internal const string CompleteTag = SorceryZdoKeys.Dream.Complete;
        internal const string SeedTag = SorceryZdoKeys.Dream.Seed;
        internal const string OriginTag = SorceryZdoKeys.Dream.Origin;
        private readonly List<ZDO> nearby = new List<ZDO>();
        private readonly HashSet<ZDOID> tracked = new HashSet<ZDOID>();
        private readonly Dictionary<string,ZDOID> roots = new Dictionary<string,ZDOID>();
        internal bool IsRoot(DreamRun run,ZDOID id) => roots.TryGetValue(run.id+":"+run.revision,out var root) && root==id;
        internal bool HasRoot(DreamRun run) => roots.TryGetValue(run.id + ":" + run.revision, out var id)
            && ZDOMan.instance.GetZDO(id)?.GetBool(CompleteTag, false) == true;
        private static readonly AccessTools.FieldRef<ZDOMan, Dictionary<ZDOID, ZDO>> All = AccessTools.FieldRefAccess<ZDOMan, Dictionary<ZDOID, ZDO>>("m_objectsByID");
        internal DreamFloorManager()
        {
            // One startup scan finds tagged objects even after a server restart.
            foreach (var zdo in All(ZDOMan.instance).Values)
                if (!string.IsNullOrEmpty(zdo.GetString(RunTag, ""))) tracked.Add(zdo.m_uid);
        }
        internal static bool Contains(DreamAssignment assignment, Vector3 position, float margin = 0)
        {
            Vector3 local=position-(Vector3)assignment.position;
            return Mathf.Abs(local.x)<=DreamFloorPlanner.RegionHalfSize+margin && Mathf.Abs(local.z)<=DreamFloorPlanner.RegionHalfSize+margin
                && local.y>=-12-margin && local.y<=20+margin;
        }
        internal static bool Contains(DreamRun run, Vector3 position,float margin=0) => run.layout!=null
            && run.layout.bounds.Contains(DreamFloorPlanner.Sub(position,run.region),margin);
        internal void CheckVacant(DreamAssignment assignment,string run)
        {
            if (!IsVacant(assignment,run,out var blocker)) throw new InvalidOperationException("Foreign network object occupies reserved dream instance: "+blocker);
        }
        internal bool IsVacant(DreamAssignment assignment,string run=null) => IsVacant(assignment,run,out _);
        private bool IsVacant(DreamAssignment assignment,string run,out string blocker)
        {
            blocker=null;
            foreach (var zdo in Nearby(assignment.position))
            {
                if(!Contains(assignment,zdo.GetPosition(),40))continue;
                var prefab=ZNetScene.instance.GetPrefab(zdo.GetPrefab());
                long occupant=prefab && prefab.GetComponent<Player>() ? zdo.GetLong(ZDOVars.s_playerID,0) : 0;
                if(DreamRunRules.BlocksRegion(assignment.player,occupant,zdo.GetString(RunTag,""),run))
                {
                    if(DreamRegionOccupancy.IsTransientEffect(zdo,prefab))continue;
                    // ZDO-only intruders do not execute Character.CustomFixedUpdate.
                    // Recover foreign creatures before rejecting an otherwise
                    // valid floor, retaining fail-closed behavior for other objects.
                    var origin = Vector3.positiveInfinity;
                    DreamRunManager.Current?.TryOrdinaryOriginAt(zdo.GetPosition(), out origin);
                    if (DreamEntityIsolation.EvacuateZdo(zdo,prefab,origin)) continue;
                    blocker="prefab="+(prefab?prefab.name:zdo.GetPrefab().ToString())+" position="+zdo.GetPosition()+" occupant="+occupant;
                    return false;
                }
            }
            return true;
        }
        internal void EvacuateForeignCharacters(DreamRun run, DreamAssignment assignment)
        {
            if (run == null || assignment == null || !DreamTeleportService.Ordinary(run.origin)) return;
            foreach (var data in Nearby(assignment.position))
            {
                if (!Contains(assignment,data.GetPosition(),40)) continue;
                var prefab = ZNetScene.instance.GetPrefab(data.GetPrefab());
                DreamEntityIsolation.EvacuateZdo(data,prefab,run.origin);
            }
        }
        private List<ZDO> Nearby(Vector3 point)
        {
            nearby.Clear();
            ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(point), new SimulationDistance(3, 0), nearby, null);
            return nearby;
        }
        internal void Track(ZDO zdo) => tracked.Add(zdo.m_uid);
        internal void CleanOrphans(HashSet<string> liveRuns)
        {
            foreach (var id in tracked.ToArray())
            {
                var zdo = ZDOMan.instance.GetZDO(id);
                if (zdo != null && Guid.TryParseExact(zdo.GetString(RunTag, ""), "N", out _) && !liveRuns.Contains(zdo.GetString(RunTag, ""))) Destroy(zdo);
            }
        }
        private List<ZDO> Objects(DreamRun run)
        {
            foreach (var zdo in Nearby(run.destination))
                if (zdo.GetString(RunTag, "") == run.id) tracked.Add(zdo.m_uid);
            var result = new List<ZDO>();
            foreach (var id in tracked.ToArray())
            {
                var zdo = ZDOMan.instance.GetZDO(id);
                if (zdo == null) { tracked.Remove(id); continue; }
                if (zdo.GetString(RunTag, "") == run.id) result.Add(zdo);
            }
            return result;
        }
        internal ZDO Ensure(DreamRun run, DreamAssignment assignment)
        {
            using var timing = DreamLoadProfile.Measure("server_network_objects",true);
            var existing = Objects(run).Where(z => z.GetPrefab() == SorceryPrefabIds.World.DreamRoom.GetStableHashCode()
                && z.GetInt(FloorTag, -1) == run.floor && z.GetInt(RevisionTag, -1) == run.revision).ToArray();
            if (existing.Length == 1 && existing[0].GetBool(CompleteTag, false)) { roots[run.id+":"+run.revision]=existing[0].m_uid; return existing[0]; }
            if (existing.Length > 1) throw new InvalidOperationException("Duplicate dream floor roots.");
            if (existing.Length == 1) Clean(run);
            CheckVacant(assignment,run.id);
            var room = ZDOMan.instance.CreateNewZDO(assignment.position, SorceryPrefabIds.World.DreamRoom.GetStableHashCode());
            room.SetPrefab(SorceryPrefabIds.World.DreamRoom.GetStableHashCode());
            room.Persistent = true; room.SetType(ZDO.ObjectType.Solid); room.SetRotation(Quaternion.identity);
            room.Set(SorceryZdoKeys.Dream.Layout,DreamCodec.Encode(run.layout));
            if (run.content != null) room.Set(SorceryZdoKeys.Dream.Content, DreamCodec.Encode(run.content));
            Tag(room, run); room.Set(SeedTag, run.seed); Track(room);
            var restoredEnemies = new HashSet<string>(StringComparer.Ordinal);
            foreach (var saved in run.objects)
            {
                if (saved.enemy != null && (!DreamEnemyLedger.Alive(run,saved.enemy) || !restoredEnemies.Add(saved.enemy))) continue;
                var zdo = ZDOMan.instance.CreateNewZDO(saved.position, saved.prefab);
                zdo.Deserialize(new ZPackage(Convert.FromBase64String(saved.data)));
                zdo.SetPosition(saved.position); Tag(zdo, run); Track(zdo);
            }
            EnsureEnemies(run);
            room.Set(CompleteTag, true); roots[run.id+":"+run.revision]=room.m_uid;
            if (run.layout.kind == DreamFloorKind.Arena)
                UnityEngine.Debug.Log("[DreamArena] run=" + run.id + " floor=" + run.floor + " seed=" + run.seed
                    + " generator=" + run.layout.arena.generator + " preset=" + run.layout.arena.preset + " decorations=" + run.layout.arena.decorations.Count
                    + " size=" + run.layout.arena.width + "x" + run.layout.arena.length + " roots=1");
            else UnityEngine.Debug.Log("[DreamFloor] run="+run.id+" floor="+run.floor+" seed="+run.seed
                +" generator="+run.layout.generator+" catalog="+run.layout.catalog+" rooms="+run.layout.rooms.Count
                +" transitions="+(run.layout.rooms.Count-1)+" rejected="+run.layout.rejected
                +" themes="+string.Join(",",run.layout.rooms.Select(p=>DreamFloorPlanner.Definition(p.room).theme).Distinct())+" depth="+DreamFloorPlanner.Depth(run.layout,run.layout.exit)
                +" attempt="+run.layout.attempt+" fallback=none");
            return room;
        }
        internal void EnsureEnemies(DreamRun run)
        {
            var existing = new HashSet<string>(Objects(run).Where(z => z.GetInt(FloorTag, 0) == run.floor
                && z.GetInt(RevisionTag, 0) == run.revision).Select(z => z.GetString(SorceryZdoKeys.Dream.Enemy, "")));
            if (run.content?.enemies != null)
                foreach (var enemy in run.content.enemies.Where(e => !e.dead && (e.wave == 0 || e.spawned) && !existing.Contains(e.id)))
                {
                    var prefab = ZNetScene.instance.GetPrefab(enemy.prefab);
                    if (!prefab || !prefab.GetComponent<Character>() || !prefab.GetComponent<MonsterAI>() || !prefab.GetComponent<CharacterDrop>())
                        throw new InvalidOperationException("Vanilla dream enemy prefab unavailable: " + enemy.prefab);
                    // The server creates native network data once. ZNetScene instantiates
                    // the real creature on the peers that load this region; normal AI ownership applies.
                    var zdo = ZDOMan.instance.CreateNewZDO(DreamFloorPlanner.Add(run.region,enemy.position),enemy.prefab.GetStableHashCode());
                    zdo.SetPrefab(enemy.prefab.GetStableHashCode()); zdo.Persistent = true; zdo.SetType(ZDO.ObjectType.Default);
                    zdo.SetRotation(Quaternion.Euler(0,enemy.yaw,0)); Tag(zdo,run);
                    zdo.Set(SorceryZdoKeys.Dream.Enemy,enemy.id); zdo.Set(SorceryZdoKeys.Dream.EnemyPlayer,run.player);
                    zdo.Set(SorceryZdoKeys.Dream.NoDrops,true); Track(zdo);
                }
        }
        internal void PublishContent(DreamRun run)
        {
            if (roots.TryGetValue(run.id + ":" + run.revision, out var id))
                ZDOMan.instance.GetZDO(id)?.Set(SorceryZdoKeys.Dream.Content, DreamCodec.Encode(run.content));
        }
        internal static void Tag(ZDO zdo, DreamRun run)
        { zdo.Set(RunTag, run.id); zdo.Set(FloorTag, run.floor); zdo.Set(RevisionTag, run.revision);
            zdo.Set(SorceryZdoKeys.Dream.Arena, run.layout.kind == DreamFloorKind.Arena);
            zdo.Set(OriginTag, (Vector3)run.region);
            zdo.Set(SorceryZdoKeys.Dream.BoundsMin,(Vector3)run.layout.bounds.min);
            zdo.Set(SorceryZdoKeys.Dream.BoundsMax,(Vector3)run.layout.bounds.max); }
        internal List<DreamObjectState> Snapshot(DreamRun run, DreamRun checkpoint)
        {
            var saved = new List<DreamObjectState>();
            foreach (var zdo in Objects(run))
            {
                if (!zdo.Persistent || zdo.GetPrefab() == SorceryPrefabIds.World.DreamRoom.GetStableHashCode()
                    || zdo.GetInt(FloorTag, -1) != run.floor || zdo.GetInt(RevisionTag, -1) != run.revision) continue;
                var enemy = zdo.GetString(SorceryZdoKeys.Dream.Enemy, "");
                if (DreamEnemyRuntime.IsEnemy(zdo))
                {
                    // Health may arrive before the owner's destruction message.
                    // A checkpoint must not preserve that dying creature as alive.
                    if (enemy.Length > 0 && zdo.GetFloat(ZDOVars.s_health,float.MaxValue) <= 0)
                        DreamEnemyLedger.Retire(checkpoint,run.floor,run.revision,enemy, DreamFloorPlanner.Sub(zdo.GetPosition(),run.region));
                    if (enemy.Length > 0 && !DreamEnemyLedger.Alive(checkpoint,enemy)) continue;
                }
                var data = new ZPackage(); zdo.Serialize(data);
                saved.Add(new DreamObjectState { prefab = zdo.GetPrefab(), position = zdo.GetPosition(), data = Convert.ToBase64String(data.GetArray()),
                    enemy = enemy.Length == 0 ? null : enemy });
            }
            return saved;
        }
        internal void CleanPrevious(DreamRun run)
        {
            foreach(var zdo in Objects(run))
                if(zdo.GetInt(FloorTag,0)!=run.floor || zdo.GetInt(RevisionTag,0)!=run.revision) RemoveForUnload(zdo);
        }
        internal void Clean(DreamRun run)
        {
            foreach (var zdo in Objects(run)) RemoveForUnload(zdo);
        }
        private void RemoveForUnload(ZDO zdo)
        {
            // Unloading/suspending is not a death. Keep the no-drop flag until native teardown.
            if (DreamEnemyRuntime.IsEnemy(zdo)) zdo.Set(SorceryZdoKeys.Dream.Enemy, "");
            Destroy(zdo);
        }
        internal void RemoveEscaped(DreamRun run, DreamAssignment assignment)
        {
            foreach (var zdo in Objects(run))
                if (zdo.GetInt(FloorTag, -1) != run.floor || zdo.GetInt(RevisionTag, -1) != run.revision
                    || !Contains(run, zdo.GetPosition(), 12)) Destroy(zdo);
        }
        private void Destroy(ZDO zdo)
        {
            if(zdo.GetPrefab()==SorceryPrefabIds.World.DreamRoom.GetStableHashCode())
                roots.Remove(zdo.GetString(RunTag,"")+":"+zdo.GetInt(RevisionTag,0));
            // ZDOMan validates owner; take authority before queuing destruction on all peers.
            zdo.SetOwner(ZNet.GetUID()); ZDOMan.instance.DestroyZDO(zdo); tracked.Remove(zdo.m_uid);
        }
    }
}
