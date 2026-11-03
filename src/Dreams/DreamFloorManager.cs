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
        private static readonly AccessTools.FieldRef<ZDOMan, Dictionary<ZDOID, ZDO>> All = AccessTools.FieldRefAccess<ZDOMan, Dictionary<ZDOID, ZDO>>("m_objectsByID");
        internal DreamFloorManager()
        {
            // One startup scan finds tagged objects even after a server restart.
            foreach (var zdo in All(ZDOMan.instance).Values)
                if (!string.IsNullOrEmpty(zdo.GetString(RunTag, ""))) tracked.Add(zdo.m_uid);
        }
        internal static bool Contains(DreamAssignment assignment, Vector3 position, float margin = 0)
        {
            Vector3 origin = assignment.position;
            return Mathf.Abs(position.x - origin.x) <= assignment.size / 2 + margin
                && Mathf.Abs(position.z - origin.z) <= assignment.size / 2 + margin
                && position.y >= origin.y - 2 - margin && position.y <= origin.y + 6 + margin;
        }
        internal void CheckVacant(DreamAssignment assignment)
        {
            if (!IsVacant(assignment)) throw new InvalidOperationException("Foreign network object occupies reserved dream instance.");
        }
        internal bool IsVacant(DreamAssignment assignment)
        {
            foreach (var zdo in Nearby(assignment.position))
                if (Contains(assignment, zdo.GetPosition(), 40) && string.IsNullOrEmpty(zdo.GetString(RunTag, "")))
                    return false;
            return true;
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
            var existing = Objects(run).Where(z => z.GetPrefab() == SorceryPrefabIds.World.DreamRoom.GetStableHashCode()
                && z.GetInt(FloorTag, -1) == run.floor && z.GetInt(RevisionTag, -1) == run.revision).ToArray();
            if (existing.Length == 1 && existing[0].GetBool(CompleteTag, false)) return existing[0];
            if (existing.Length > 1) throw new InvalidOperationException("Duplicate dream floor roots.");
            if (existing.Length == 1) Clean(run);
            CheckVacant(assignment);
            var room = ZDOMan.instance.CreateNewZDO(assignment.position, SorceryPrefabIds.World.DreamRoom.GetStableHashCode());
            room.SetPrefab(SorceryPrefabIds.World.DreamRoom.GetStableHashCode());
            room.Persistent = true; room.SetType(ZDO.ObjectType.Solid); room.SetRotation(Quaternion.identity);
            room.Set(SorceryZdoKeys.Dream.Slot, assignment.slot); room.Set(SorceryZdoKeys.Dream.Size, assignment.size);
            room.Set(SorceryZdoKeys.Dream.Owner, run.player); room.Set(SorceryZdoKeys.Dream.Session, run.id);
            Tag(room, run); room.Set(SeedTag, run.seed); Track(room);
            foreach (var saved in run.objects)
            {
                var zdo = ZDOMan.instance.CreateNewZDO(saved.position, saved.prefab);
                zdo.Deserialize(new ZPackage(Convert.FromBase64String(saved.data)));
                zdo.SetPosition(saved.position); Tag(zdo, run); Track(zdo);
            }
            room.Set(CompleteTag, true);
            return room;
        }
        internal static void Tag(ZDO zdo, DreamRun run)
        { zdo.Set(RunTag, run.id); zdo.Set(FloorTag, run.floor); zdo.Set(RevisionTag, run.revision);
            zdo.Set(OriginTag, (Vector3)run.destination); zdo.Set(SorceryZdoKeys.Dream.Size, run.size); }
        internal List<DreamObjectState> Snapshot(DreamRun run)
        {
            var saved = new List<DreamObjectState>();
            foreach (var zdo in Objects(run))
            {
                if (!zdo.Persistent || zdo.GetPrefab() == SorceryPrefabIds.World.DreamRoom.GetStableHashCode()
                    || zdo.GetInt(FloorTag, -1) != run.floor || zdo.GetInt(RevisionTag, -1) != run.revision) continue;
                var data = new ZPackage(); zdo.Serialize(data);
                saved.Add(new DreamObjectState { prefab = zdo.GetPrefab(), position = zdo.GetPosition(), data = Convert.ToBase64String(data.GetArray()) });
            }
            return saved;
        }
        internal void Clean(DreamRun run)
        {
            foreach (var zdo in Objects(run)) Destroy(zdo);
        }
        internal void RemoveEscaped(DreamRun run, DreamAssignment assignment)
        {
            foreach (var zdo in Objects(run))
                if (zdo.GetInt(FloorTag, -1) != run.floor || zdo.GetInt(RevisionTag, -1) != run.revision
                    || !Contains(assignment, zdo.GetPosition(), 12)) Destroy(zdo);
        }
        private void Destroy(ZDO zdo)
        {
            // ZDOMan validates owner; take authority before queuing destruction on all peers.
            zdo.SetOwner(ZNet.GetUID()); ZDOMan.instance.DestroyZDO(zdo); tracked.Remove(zdo.m_uid);
        }
    }
}
