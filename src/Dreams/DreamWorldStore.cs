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
        private readonly DreamConfig config;
        internal DreamRunJournal Journal { get; private set; }
        internal readonly DreamFloorManager Floors;
        internal DreamWorldStore(DreamConfig config)
        {
            this.config = config;
            var directory = Path.Combine(Paths.ConfigPath, "UtilitySorceryDreams"); Directory.CreateDirectory(directory);
            path = Path.Combine(directory, ZNet.instance.GetWorldUID() + ".runs");
            Journal = File.Exists(path) ? DreamCodec.Decode<DreamRunJournal>(File.ReadAllText(path)) : new DreamRunJournal { world = ZNet.instance.GetWorldUID() };
            Validate(Journal);
            if (Journal.world != ZNet.instance.GetWorldUID()) throw new InvalidDataException("Dream journal belongs to another world.");
            Floors = new DreamFloorManager();
            var liveRuns = new HashSet<string>(); foreach (var run in Journal.runs) liveRuns.Add(run.id);
            Floors.CleanOrphans(liveRuns);
            foreach (var run in Journal.runs)
            {
                run.peer = 0;
                // Journal checkpoint is the common inventory/floor checkpoint, regardless
                // of whether the native world save reached disk before a crash.
                Floors.Clean(run);
                if (run.state != DreamRunState.RewardPending && run.state != DreamRunState.DeathPending)
                    run.state = DreamRunState.Suspended;
            }
            Save();
        }
        internal DreamAssignment Assign(long player)
        {
            var existing = Journal.assignments.Find(a => a.player == player);
            if (existing != null) return existing;
            for (int slot = 0; slot < config.Count.Value; slot++)
            {
                if (Journal.assignments.Exists(a => a.slot == slot)) continue;
                var assignment = new DreamAssignment { player = player, slot = slot, position = config.RunPosition(slot), size = config.Size.Value };
                foreach (var other in Journal.assignments)
                    if (Vector3.Distance(assignment.position, other.position) < 1024) throw new InvalidDataException("Dream assignments overlap.");
                Floors.CheckVacant(assignment);
                Journal.assignments.Add(assignment);
                try { Save(); } catch { Journal.assignments.Remove(assignment); throw; }
                return assignment;
            }
            throw new InvalidOperationException("No unassigned dream region is available.");
        }
        internal void Save() => DreamCodec.AtomicWrite(path, Journal, Validate);
        internal void Transaction(Action mutation)
        {
            var before = DreamCodec.Copy(Journal);
            try { mutation(); Save(); } catch { Journal = before; throw; }
        }
        internal static void Validate(DreamRunJournal journal)
        {
            if (journal == null || journal.version != 1 || journal.world == 0 || journal.runs == null || journal.assignments == null)
                throw new InvalidDataException("Unsupported dream world journal; source preserved.");
            var owners = new HashSet<long>(); var slots = new HashSet<int>();
            foreach (var a in journal.assignments)
            {
                if (a == null || a.player == 0 || a.slot < 0 || !owners.Add(a.player) || !slots.Add(a.slot) || !a.position.Finite
                    || a.position.y < 4000 || a.position.y > 8000 || Math.Abs(a.position.x) > 9500 || Math.Abs(a.position.z) > 9500
                    || !DreamPoint.FiniteValue(a.size) || a.size < 8 || a.size > 32) throw new InvalidDataException("Invalid dream assignment.");
                foreach (var b in journal.assignments)
                    if (a != b && Math.Sqrt(Math.Pow(a.position.x - b.position.x, 2) + Math.Pow(a.position.z - b.position.z, 2)) < 1024)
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
        }
    }
}
