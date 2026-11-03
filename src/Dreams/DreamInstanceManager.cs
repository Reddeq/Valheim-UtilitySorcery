using ReddeqsUtilitySorcery.Core;
using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamInstanceManager
    {
        private readonly ManualLogSource log;
        private readonly string path;
        internal readonly List<DreamInstance> Instances = new List<DreamInstance>();
        internal DreamJournal Journal { get; }
        // The public API only searches named prefabs. A one-time world scan is needed
        // to reject foreign ZDOs at reserved coordinates, including unloaded geometry.
        private static readonly AccessTools.FieldRef<ZDOMan, Dictionary<ZDOID, ZDO>> objects =
            AccessTools.FieldRefAccess<ZDOMan, Dictionary<ZDOID, ZDO>>("m_objectsByID");
        internal DreamInstanceManager(DreamConfig config, ManualLogSource log)
        {
            this.log = log;
            var world = ZNet.instance.GetWorldUID();
            var directory = Path.Combine(Paths.ConfigPath, "UtilitySorceryDreams");
            Directory.CreateDirectory(directory);
            path = Path.Combine(directory, world + ".json");
            Journal = File.Exists(path) ? JsonUtility.FromJson<DreamJournal>(File.ReadAllText(path)) : new DreamJournal { world = world };
            if (Journal == null || Journal.version != 1 || Journal.world != world || Journal.sessions == null)
                throw new InvalidDataException("Unsupported or damaged Dream journal; entry disabled, client recovery remains available.");
            // Restart always recovers characters to the ordinary world. Return records
            // remain durable, but stale reservations never permanently exhaust the pool.
            foreach (var session in Journal.sessions) { session.state = DreamState.Returning; session.slot = -1; }
            var rooms = new List<ZDO>();
            int cursor = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(SorceryPrefabIds.World.DreamRoom, rooms, ref cursor)) { }
            foreach (var zdo in rooms)
            {
                // New run roots have their own durable journal and lifecycle.
                if (!string.IsNullOrEmpty(zdo.GetString(DreamFloorManager.RunTag, ""))) continue;
                var id = zdo.GetInt(SorceryZdoKeys.Dream.Slot, -1);
                if (id < 0 || Instances.Exists(r => r.Id == id)) throw new InvalidDataException("Duplicate/invalid Dream room slot: " + id);
                Instances.Add(new DreamInstance { Id = id, Position = zdo.GetPosition(), Size = zdo.GetFloat(SorceryZdoKeys.Dream.Size, 16), Room = zdo });
                zdo.Set(SorceryZdoKeys.Dream.Session, "");
                zdo.Set(SorceryZdoKeys.Dream.Owner, 0L);
            }
            // Existing ZDO coordinates win over edited config. Moving an existing room
            // would move its saved collider out from under reconnecting characters.
            for (int i = 0; i < config.Count.Value; i++)
                if (!Instances.Exists(r => r.Id == i)) Instances.Add(new DreamInstance { Id = i, Position = config.Position(i), Size = config.Size.Value });
            Instances.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (var room in Instances)
            {
                if (Mathf.Abs(room.Position.x) > 9500 || Mathf.Abs(room.Position.z) > 9500 || room.Position.y < 4000)
                    throw new InvalidDataException("Dream slot lies outside the reserved interior region.");
                foreach (var other in Instances)
                    if (other.Id != room.Id && Vector2.Distance(new Vector2(room.Position.x, room.Position.z), new Vector2(other.Position.x, other.Position.z)) < 256)
                        throw new InvalidDataException("Dream slots must have at least 256m horizontal separation.");
                foreach (var other in objects(ZDOMan.instance).Values)
                    if (other.GetPrefab() != SorceryPrefabIds.World.DreamRoom.GetStableHashCode() && Vector3.Distance(other.GetPosition(), room.Position) < room.Size + 32)
                        throw new InvalidDataException("Foreign network geometry occupies Dream slot " + room.Id);
            }
            Save();
            log.LogInfo("[Dream] Pool restored: rooms=" + Instances.Count + ", recovery records=" + Journal.sessions.Count);
        }
        internal DreamInstance Allocate(DreamSession session)
        {
            var room = Instances.Find(r => r.Owner == 0);
            if (room == null) return null;
            EnsureRoom(room);
            session.slot = room.Id;
            session.destination = room.Position + Vector3.up * 0.15f;
            room.Owner = session.player;
            room.Session = session.id;
            room.Room.Set(SorceryZdoKeys.Dream.Owner, session.player);
            room.Room.Set(SorceryZdoKeys.Dream.Session, session.id);
            Journal.sessions.Add(session);
            try { Save(); }
            catch { Journal.sessions.Remove(session); Release(room); throw; }
            log.LogInfo("[Dream] Allocated slot=" + room.Id + " player=" + session.player + " session=" + session.id);
            return room;
        }
        internal void EnsureRoom(DreamInstance room)
        {
            if (room.Room != null && ZDOMan.instance.GetZDO(room.Room.m_uid) == room.Room
                && room.Room.GetPrefab() == SorceryPrefabIds.World.DreamRoom.GetStableHashCode() && room.Room.GetInt(SorceryZdoKeys.Dream.Slot, -1) == room.Id) return;
            // Last boundary before world mutation; callers must reject normal entry/create requests first.
            if (!DreamConfig.RoomCreationEnabled) throw new InvalidOperationException("Dream room creation is disabled in main builds.");
            // Create the actual persistent ZDO on the authority, even when the dedicated
            // server has not loaded this zone. ZNetScene instantiates it on each peer.
            var zdo = ZDOMan.instance.CreateNewZDO(room.Position, SorceryPrefabIds.World.DreamRoom.GetStableHashCode());
            zdo.SetPrefab(SorceryPrefabIds.World.DreamRoom.GetStableHashCode());
            zdo.Persistent = true;
            zdo.SetType(ZDO.ObjectType.Solid);
            zdo.SetRotation(Quaternion.identity);
            zdo.Set(SorceryZdoKeys.Dream.Slot, room.Id);
            zdo.Set(SorceryZdoKeys.Dream.Size, room.Size);
            room.Room = zdo;
            log.LogInfo("[Dream] Created network room slot=" + room.Id + " zdo=" + zdo.m_uid);
        }
        internal void Release(DreamInstance room)
        {
            if (room == null || room.Owner == 0) return;
            log.LogInfo("[Dream] Released slot=" + room.Id + " session=" + room.Session);
            room.Owner = 0;
            room.Session = "";
            room.Room?.Set(SorceryZdoKeys.Dream.Owner, 0L);
            room.Room?.Set(SorceryZdoKeys.Dream.Session, "");
        }
        internal void Retire(DreamSession session, bool completed)
        {
            Release(Instances.Find(r => r.Id == session.slot && r.Session == session.id));
            session.slot = -1;
            session.state = DreamState.Returning;
            if (completed) Journal.sessions.Remove(session);
            Save();
        }
        internal void Save()
        {
            var temporary = path + ".tmp";
            var bytes = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(Journal, true));
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
            else File.Move(temporary, path);
        }
    }
}
