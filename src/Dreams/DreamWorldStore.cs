using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamWorldStore
    {
        private readonly string path;
        internal DreamRunJournal Journal { get; private set; }
        internal readonly DreamFloorManager Floors;
        internal DreamWorldStore()
        {
            var directory = Path.Combine(Paths.ConfigPath, "UtilitySorceryDreams"); Directory.CreateDirectory(directory);
            path = Path.Combine(directory, ZNet.instance.GetWorldUID() + ".runs");
            Journal = File.Exists(path) ? DreamCodec.Decode<DreamRunJournal>(File.ReadAllText(path)) : new DreamRunJournal { world = ZNet.instance.GetWorldUID() };
            Validate(Journal);
            if (Journal.world != ZNet.instance.GetWorldUID()) throw new InvalidDataException("Dream journal belongs to another world.");
            if (Journal.version == 1)
            {
                if (!File.Exists(path + ".v1.bak")) File.Copy(path, path + ".v1.bak");
                Journal.version = 2; // Historical completed challenges do not mint new rewards.
            }
            Floors = new DreamFloorManager();
            var liveRuns = new HashSet<string>(); foreach (var run in Journal.runs) liveRuns.Add(run.id);
            Floors.CleanOrphans(liveRuns);
            foreach (var run in Journal.runs)
            {
                DreamRunRules.RecoverAfterRestart(run);
                // Journal checkpoint is the common inventory/floor checkpoint, regardless
                // of whether the native world save reached disk before a crash.
                Floors.Clean(run);
            }
            Save();
        }
        internal DreamAssignment Assign(long player)
        {
            var existing = Journal.assignments.Find(a => a.player == player);
            if (existing != null) return existing;
            var assignment=DreamRegionAllocator.Find(player,Journal.assignments,a=>Floors.IsVacant(a));
            Journal.assignments.Add(assignment);
            try {Save();}catch {Journal.assignments.Remove(assignment);throw;}
            return assignment;
        }

        internal void Save() => DreamCodec.AtomicWrite(path, Journal, Validate);
        internal void Transaction(Action mutation)
        {
            var before = DreamCodec.Copy(Journal);
            try { mutation(); DreamBossRewards.Collect(Journal); Save(); } catch { Journal = before; throw; }
        }
        internal static void Validate(DreamRunJournal journal)
        {
            if (journal == null || journal.version < 1 || journal.version > 2 || journal.world == 0 || journal.runs == null || journal.assignments == null)
                throw new InvalidDataException("Unsupported dream world journal; source preserved.");
            var owners = new HashSet<long>(); var slots = new HashSet<int>();
            foreach (var a in journal.assignments)
            {
                if (a == null || a.player == 0 || a.slot < 0 || !owners.Add(a.player) || !slots.Add(a.slot) || !a.position.Finite
                    || a.position.y < 4000 || a.position.y > 8000 || Math.Abs(a.position.x) > 9500 || Math.Abs(a.position.z) > 9500
                    ) throw new InvalidDataException("Invalid dream assignment.");
                foreach (var b in journal.assignments)
                    if (a != b && DreamRegionAllocator.DistanceSquared(a.position,b.position)<DreamRegionAllocator.Spacing*DreamRegionAllocator.Spacing)
                        throw new InvalidDataException("Dream assignments intersect network visibility ranges.");
            }
            owners.Clear();
            var ids = new HashSet<string>();
            foreach (var run in journal.runs)
            {
                DreamPersistence.ValidateRun(run);
                if (run.world != journal.world || !owners.Add(run.player) || !ids.Add(run.id)
                    || !journal.assignments.Exists(a => a.player == run.player && a.slot == run.slot)) throw new InvalidDataException("Foreign/duplicate run or assignment.");
            }
            var rewards = new HashSet<string>();
            foreach (var reward in journal.bossRewards ?? new List<DreamBossReward>())
            {
                DreamBossRewards.Validate(reward);
                if (!rewards.Add(reward.id)) throw new InvalidDataException("Duplicate dream boss reward.");
            }
        }
    }
}
