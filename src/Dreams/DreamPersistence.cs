using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamCodec
    {
        internal const int MaximumBytes = 8 * 1024 * 1024;
        internal static string Encode<T>(T value)
        {
            using var timing = DreamPersistenceMetrics.Measure(DreamPersistenceStage.Serialization);
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
                var bytes = stream.ToArray();
                if (bytes.Length > MaximumBytes) throw new InvalidDataException("Dream data exceeds safety limit.");
                return "1|" + Hash(bytes) + "|" + Convert.ToBase64String(bytes);
            }
        }
        internal static T Decode<T>(string encoded)
        {
            using var timing = DreamPersistenceMetrics.Measure(DreamPersistenceStage.Serialization);
            if (encoded == null || encoded.Length > MaximumBytes * 2) throw new InvalidDataException("Invalid dream envelope size.");
            var parts = encoded.Split('|');
            if (parts.Length != 3 || parts[0] != "1") throw new InvalidDataException("Unsupported dream envelope version.");
            var bytes = Convert.FromBase64String(parts[2]);
            if (bytes.Length > MaximumBytes || Hash(bytes) != parts[1]) throw new InvalidDataException("Dream checksum mismatch.");
            using (var stream = new MemoryStream(bytes)) return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }
        internal static T Copy<T>(T data) => Decode<T>(Encode(data));
        private static string Hash(byte[] bytes)
        { using (var hash = SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(bytes)); }
        internal static void AtomicWrite<T>(string path, T value, Action<T> validate)
        {
            using var timing = DreamPersistenceMetrics.Measure(DreamPersistenceStage.Save);
            validate(value);
            var encoded = Encode(value);
            validate(Decode<T>(encoded));
            if (File.Exists(path)) validate(Decode<T>(File.ReadAllText(path)));
            var bytes = Encoding.UTF8.GetBytes(encoded);
            using (var stream = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            if (File.Exists(path)) File.Replace(path + ".tmp", path, path + ".bak");
            else File.Move(path + ".tmp", path);
        }
    }
    internal static class DreamPersistence
    {
        internal const string RunsKey = Core.SorcerySaveKeys.DreamRuns;
        internal const string DeathsKey = Core.SorcerySaveKeys.DreamDeaths;
        internal static DreamArchive Read(Player player)
        {
            var archive = player.m_customData.TryGetValue(RunsKey, out var saved)
                ? DreamCodec.Decode<DreamArchive>(saved) : new DreamArchive { player = player.GetPlayerID() };
            Validate(archive, player.GetPlayerID()); return archive;
        }
        internal static DreamRun Find(Player player, long world) => Read(player).runs.Find(r => r.world == world);
        internal static void Store(Player player, DreamRun run)
        {
            var archive = Read(player);
            player.m_customData[RunsKey] = PrepareArchive(archive, run);
        }
        internal static string PrepareArchive(DreamArchive archive, DreamRun run)
        {
            var previous = archive.runs.Find(r => r.world == run.world);
            if (previous != null && previous.id == run.id && previous.checkpoint > run.checkpoint)
                throw new InvalidDataException("Dream checkpoint revision would move backwards.");
            archive.runs.RemoveAll(r => r.world == run.world);
            archive.runs.Add(DreamCodec.Copy(run));
            Validate(archive, archive.player);
            var saved = DreamCodec.Encode(archive);
            Validate(DreamCodec.Decode<DreamArchive>(saved), archive.player);
            return saved;
        }
        internal static void Remove(Player player, long world, string runId)
        {
            var archive = Read(player);
            archive.runs.RemoveAll(r => r.world == world && r.id == runId);
            player.m_customData[RunsKey] = DreamCodec.Encode(archive);
        }
        internal static void ValidateRun(DreamRun run)
        {
            if (run?.bossVictories != null)
            {
                var ids = new HashSet<string>();
                foreach (var reward in run.bossVictories)
                {
                    DreamBossRewards.Validate(reward);
                    if (reward.run != run.id || reward.player != run.player || reward.selected || !ids.Add(reward.id))
                        throw new InvalidDataException("Invalid run boss victory ledger.");
                }
            }
            if (run == null || run.version != 1 || !Guid.TryParseExact(run.id, "N", out _) || run.player == 0 || run.world == 0
                || run.slot < 0 || run.floor < 1 || run.revision < 1 || run.checkpoint < 0 || run.rewardFragments < 0
                || !Enum.IsDefined(typeof(DreamRunState), run.state) || !Enum.IsDefined(typeof(DreamFloorKind), run.nextFloorKind) || !run.origin.Finite || !run.destination.Finite
                || !DreamPoint.FiniteValue(run.heading) || !run.region.Finite
                || run.objects == null || run.objects.Count > 1024)
                throw new InvalidDataException("Unsupported or damaged dream run.");
            if(run.previousFloor!=null)
            {
                var previous=run.previousFloor;
                if(previous.previousFloor!=null || previous.id!=run.id || previous.world!=run.world || previous.player!=run.player
                    || previous.floor!=run.floor-1 || previous.revision!=run.revision-1)
                    throw new InvalidDataException("Invalid previous floor checkpoint.");
                ValidateRun(previous);
            }
            if (run.layout != null)
            {
                if(run.layout.seed!=run.seed || run.layout.floor!=run.floor) throw new InvalidDataException("Mismatched floor checkpoint.");
                if (run.layout.kind == DreamFloorKind.Arena) DreamArenaValidationCache.Validate(run);
                else DreamFloorPlanner.Validate(run.layout);
            }
            if (run.character != null) DreamCharacterContext.Validate(run.character);
            DreamEncounterSchedule.Validate(run);
            DreamPassageState.Validate(run);
            DreamFloorContent.Validate(run.content, run.layout);
            foreach (var item in run.objects)
                if (item == null || !item.position.Finite || string.IsNullOrEmpty(item.data) || item.data.Length > 1024 * 1024)
                    throw new InvalidDataException("Invalid dream floor object.");
            var enemyObjects = new HashSet<string>();
            foreach (var item in run.objects)
                if (item.enemy != null && (!DreamEnemyLedger.Alive(run,item.enemy) || !enemyObjects.Add(item.enemy)
                    || item.prefab != run.content.enemies.Find(e => e.id == item.enemy).prefab.GetStableHashCode()))
                    throw new InvalidDataException("Invalid or duplicate dream enemy snapshot.");
        }
        internal static void Validate(DreamArchive archive, long player)
        {
            if (archive == null || archive.version != 1 || archive.player != player || archive.runs == null)
                throw new InvalidDataException("Unsupported or damaged character dream archive; original preserved.");
            var worlds = new HashSet<long>();
            foreach (var run in archive.runs)
            { ValidateRun(run); if (run.player != player || !worlds.Add(run.world)) throw new InvalidDataException("Duplicate/foreign dream run."); }
        }
    }
}
