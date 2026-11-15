using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamProgression
    {
        internal static bool Milestone(int floor) => floor > 0 && floor % 5 == 0;
        internal static DreamFloorKind Kind(int floor) => Milestone(floor) ? DreamFloorKind.Arena : DreamFloorKind.Dungeon;
        internal static bool Boss(int floor) => floor % 10 == 0;
        internal static bool CanExit(DreamFloorLayout layout, DreamFloorContent content, bool next)
            => layout != null && (next || Milestone(layout.floor))
                && (layout.kind != DreamFloorKind.Arena || content?.challenge?.completed == true);
        internal static DreamFloorLayout Generate(int seed, int floor, DreamFloorKind? debug = null, int encounterPlan = 0)
            => (debug ?? Kind(floor)) == DreamFloorKind.Arena ? DreamArenaPlanner.Generate(seed, floor) : DreamFloorPlanner.Generate(seed, floor, encounterPlan);
    }
    [DataContract]
    internal sealed class DreamWaveDefinition
    {
        [DataMember(IsRequired = true)] public string prefab;
        [DataMember(IsRequired = true)] public int count;
    }
    [DataContract]
    internal sealed class DreamWaveTable
    {
        [DataMember(IsRequired = true)] public int firstFloor, lastFloor, growthPerTenFloors;
        // Zero retains the historical range-start anchor for external tables.
        [DataMember(EmitDefaultValue = false)] public int growthFirstFloor;
        [DataMember(EmitDefaultValue = false)] public int? fragments;
        [DataMember(IsRequired = true)] public List<List<DreamWaveDefinition>> waves;
    }
    [DataContract]
    internal sealed class DreamBossDefinition
    {
        [DataMember(IsRequired = true)] public int floor;
        [DataMember(IsRequired = true)] public string prefab;
        // null deliberately means that balancing this boss reward is still pending.
        [DataMember(IsRequired = true)] public int? fragments;
    }
    [DataContract]
    internal sealed class DreamChallengeCatalog
    {
        [DataMember(IsRequired = true)] public int version;
        [DataMember(IsRequired = true)] public List<DreamWaveTable> arenas;
        [DataMember(IsRequired = true)] public List<DreamBossDefinition> bosses;
        private static readonly Lazy<DreamChallengeCatalog> current = new Lazy<DreamChallengeCatalog>(() =>
            DreamConfiguration.Read<DreamChallengeCatalog>("challenges.json", "UtilitySorcery.Dreams.Challenges", c => c.Validate()));
        internal static DreamChallengeCatalog Current => current.Value;
        internal void Validate()
        {
            if (version < 1 || arenas == null || arenas.Count == 0 || bosses == null || bosses.Count == 0
                || bosses.Any(b => b == null || b.floor < 10 || b.floor % 10 != 0 || !DreamSpawnPointCatalog.Identifier(b.prefab)
                    || b.fragments < 0 || b.fragments > 1000) || bosses.Select(b => b.floor).Distinct().Count() != bosses.Count)
                throw new InvalidDataException("Invalid dream boss configuration.");
            foreach (var table in arenas)
                if (table == null || table.firstFloor < 1 || table.lastFloor != 0 && table.lastFloor < table.firstFloor
                    || table.growthFirstFloor < 0 || table.growthFirstFloor > table.firstFloor || table.fragments < 0 || table.fragments > 1000
                    || table.growthPerTenFloors < 0 || table.growthPerTenFloors > 3 || table.waves == null || table.waves.Count < 1 || table.waves.Count > 12
                    || table.waves.Any(w => w == null || w.Count == 0 || w.Any(e => e == null || !DreamSpawnPointCatalog.Identifier(e.prefab)
                        || e.count < 1 || e.count > 12) || w.Sum(e => e.count) > 12))
                    throw new InvalidDataException("Invalid dream wave configuration.");
            for (int a = 0; a < arenas.Count; a++) for (int b = a + 1; b < arenas.Count; b++)
                if (arenas[a].firstFloor <= (arenas[b].lastFloor == 0 ? int.MaxValue : arenas[b].lastFloor)
                    && arenas[b].firstFloor <= (arenas[a].lastFloor == 0 ? int.MaxValue : arenas[a].lastFloor))
                    throw new InvalidDataException("Overlapping dream wave tables.");
        }
        internal DreamFloorContent Generate(DreamFloorLayout layout)
        {
            var content = new DreamFloorContent { placed = true, challenge = new DreamChallenge { boss = DreamProgression.Boss(layout.floor) },
                enemies = new List<DreamEnemy>() };
            if (content.challenge.boss)
            {
                var boss = bosses.SingleOrDefault(b => b.floor == layout.floor)
                    ?? throw new InvalidDataException("No dream boss configured for floor " + layout.floor + ".");
                content.challenge.bossPrefab = boss.prefab; content.challenge.bossFragments = boss.fragments;
                content.enemies.Add(new DreamEnemy { id = "boss-1", prefab = boss.prefab, wave = 1 });
                content.challenge.waves.Add(false);
            }
            else
            {
                var table = arenas.SingleOrDefault(t => t.firstFloor <= layout.floor && (t.lastFloor == 0 || layout.floor <= t.lastFloor))
                    ?? throw new InvalidDataException("No dream waves configured for floor " + layout.floor + ".");
                content.challenge.waveFragments = table.fragments;
                for (int wave = 0; wave < table.waves.Count; wave++)
                {
                    content.challenge.waves.Add(false);
                    int growth = (layout.floor - (table.growthFirstFloor == 0 ? table.firstFloor : table.growthFirstFloor)) / 10 * table.growthPerTenFloors;
                    foreach (var entry in table.waves[wave])
                        for (int i = 0; i < entry.count + (ReferenceEquals(entry, table.waves[wave][0])
                            ? Math.Min(growth, 12 - table.waves[wave].Sum(e => e.count)) : 0); i++)
                            content.enemies.Add(new DreamEnemy { id = "enemy-" + content.enemies.Count, prefab = entry.prefab, wave = wave + 1 });
                    if (content.enemies.Count(e => e.wave == wave + 1) > 12)
                        throw new InvalidDataException("Dream wave exceeds safe spawn capacity (12).");
                }
            }
            return content;
        }
    }
    [DataContract]
    internal sealed class DreamChallenge
    {
        [DataMember] public bool boss, completed;
        [DataMember] public int activeWave;
        [DataMember] public string bossPrefab;
        [DataMember] public int? bossFragments;
        [DataMember(EmitDefaultValue = false)] public int? waveFragments;
        [DataMember] public List<bool> waves = new List<bool>();
        internal bool CanStart(DreamFloorContent content) => !completed && (activeWave == 0 || waves[activeWave - 1]);
        internal void OnDeath(DreamFloorContent content)
        {
            if (activeWave == 0 || content.enemies.Any(e => e.wave == activeWave && !e.dead)) return;
            waves[activeWave - 1] = true;
            completed = activeWave == waves.Count;
        }
        internal bool Start(DreamRun run, DreamPoint player)
        {
            if (!CanStart(run.content)) return false;
            var enemies = run.content.enemies.Where(e => e.wave == activeWave + 1).ToArray();
            // This disc is the arena planner's flat, decoration-free central pad.
            // Select only positions away from the player's current authoritative feet.
            var points = new List<DreamPoint>();
            for (int x = -12; x <= 12; x += 4) for (int z = -12; z <= 12; z += 4)
            {
                var p = DreamFloorPlanner.P(x, .2f, z);
                if (x*x+z*z <= (boss ? 64 : 196) && DreamArenaPlanner.Distance(p, player) >= (boss ? 12 : 8)) points.Add(p);
            }
            if (boss)
            {
                var center = DreamFloorPlanner.Add(run.layout.arena.Marker(DreamArenaMarkerKind.BossSpawn).position, DreamFloorPlanner.P(0, .2f, 0));
                if (DreamArenaPlanner.Distance(center, player) >= 12) points = new List<DreamPoint> { center };
            }
            if (points.Count < enemies.Length) return false;
            var rng = new DreamRandom(unchecked((ulong)(uint)run.seed ^ ((ulong)(uint)(activeWave + 1) << 32)));
            foreach (var enemy in enemies)
            {
                int index = rng.Next(points.Count); enemy.position = points[index]; points.RemoveAt(index);
                enemy.yaw = rng.Next(360); enemy.spawned = true;
            }
            activeWave++;
            return true;
        }
        internal static void Validate(DreamFloorContent content, DreamFloorLayout layout)
        {
            var c = content.challenge;
            if (c == null || content.version != 1 || !content.placed || content.finds == null || content.finds.Count != 0 || content.encounter != null
                || c.boss != DreamProgression.Boss(layout.floor) || c.waves == null || c.waves.Count < 1 || c.waves.Count > 12
                || c.activeWave < 0 || c.activeWave > c.waves.Count || content.enemies == null || content.enemies.Count > 144
                || content.operations == null || content.operations.Count > DreamFloorContent.OperationLimit(content) || content.sequence != content.operations.Count
                || content.operations.Distinct().Count() != content.operations.Count || content.operations.Any(id => !Guid.TryParseExact(id, "N", out _))
                || (content.sequence == 0 ? content.lastOperation != null : content.lastOperation != content.operations.Last())
                || c.completed != (c.activeWave == c.waves.Count && c.waves.Last())
                || c.boss && (c.waves.Count != 1 || content.enemies.Count != 1 || c.bossPrefab != content.enemies[0].prefab
                    || c.bossFragments < 0 || c.bossFragments > 1000)
                || c.waveFragments < 0 || c.waveFragments > 1000 || c.boss && c.waveFragments.HasValue
                || content.enemies.Select(e => e?.id).Distinct().Count() != content.enemies.Count)
                throw new InvalidDataException("Invalid dream challenge checkpoint.");
            for (int wave = 1; wave <= c.waves.Count; wave++)
            {
                var enemies = content.enemies.Where(e => e != null && e.wave == wave).ToArray();
                if (enemies.Length < 1 || enemies.Length > 12 || c.waves[wave - 1] != (wave <= c.activeWave && enemies.All(e => e.dead)))
                    throw new InvalidDataException("Invalid dream wave completion ledger.");
            }
            foreach (var e in content.enemies)
                if (e == null || !DreamSpawnPointCatalog.Identifier(e.id) || !DreamSpawnPointCatalog.Identifier(e.prefab)
                    || e.wave < 1 || e.wave > c.waves.Count || e.spawned != (e.wave <= c.activeWave) || e.dead && !e.spawned
                    || !e.position.Finite || !layout.bounds.Contains(e.position) || !DreamPoint.FiniteValue(e.yaw) || e.yaw < 0 || e.yaw >= 360)
                    throw new InvalidDataException("Invalid dream challenge enemy.");
            DreamFragments.Validate(content, layout);
            DreamEnemyLoot.Validate(content, layout);
        }
    }
    internal static class DreamConfiguration
    {
        internal static string DirectoryPath;
        internal static void ValidateResources(DreamFloorContent content)
        {
            DreamLootCatalog.Current.PrepareResources();
            foreach (var name in (content?.enemies ?? new List<DreamEnemy>()).Select(e => e.prefab).Distinct())
            {
                var prefab = ZNetScene.instance.GetPrefab(name);
                if (!prefab || !prefab.GetComponent<Character>() || !prefab.GetComponent<MonsterAI>() || !prefab.GetComponent<CharacterDrop>())
                    throw new InvalidDataException("Configured dream creature is unavailable: " + name);
            }
            var items = DreamFloorContent.AllFinds(content).Select(f => f.prefab)
                .Concat((content?.encounter?.offers ?? new List<DreamOffer>()).Select(o => o.prefab)).Append(DreamFragments.Prefab);
            foreach (var name in items.Distinct())
            {
                var prefab = ObjectDB.instance.GetItemPrefab(name);
                if (!prefab || !prefab.GetComponent<ItemDrop>()) throw new InvalidDataException("Configured dream item is unavailable: " + name);
            }
        }
        internal static T Read<T>(string file, string resource, Action<T> validate)
        {
            using var embedded = typeof(DreamConfiguration).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidDataException("Dream configuration missing: " + resource);
            // Tests run without a BepInEx process; only a running game reads local overrides.
            string path = DirectoryPath == null ? null : Path.Combine(DirectoryPath, file);
            using var stream = path != null && File.Exists(path) ? File.OpenRead(path) : embedded;
            var value = (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
            validate(value); return value;
        }
    }
}
