using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamArenaMarkerKind { PlayerSpawn, ArenaCenter, BossSpawn, Exit, Wake }
    [DataContract]
    internal sealed class DreamArenaMarker
    {
        [DataMember] public DreamArenaMarkerKind kind;
        [DataMember] public DreamPoint position;
        [DataMember] public float radius, blend;
    }
    [DataContract]
    internal sealed class DreamArenaDecoration
    {
        [DataMember] public string prefab;
        [DataMember] public DreamPoint position;
        [DataMember] public float yaw, scale;
    }
    [DataContract]
    internal sealed class DreamArenaAtmosphere
    {
        [DataMember] public string id = "misty-morning";
        [DataMember] public DreamPoint sky = DreamFloorPlanner.P(.39f, .47f, .54f);
        [DataMember] public DreamPoint fog = DreamFloorPlanner.P(.53f, .61f, .65f);
        [DataMember] public DreamPoint ambient = DreamFloorPlanner.P(.37f, .43f, .47f);
        [DataMember] public float fogDensity = .035f, edgeDensity = .12f, lightIntensity = .45f;
    }
    [DataContract]
    internal sealed class DreamArenaLayout
    {
        [DataMember] public int generator = 1;
        [DataMember] public string preset = "misty-meadow";
        [DataMember] public float width = 120, length = 120, cell = 2, amplitude = 1.6f, wavelength = 36, maxGradient = .55f;
        [DataMember] public int octaves = 3;
        [DataMember] public List<DreamArenaMarker> markers = new List<DreamArenaMarker>();
        [DataMember] public List<DreamArenaDecoration> decorations = new List<DreamArenaDecoration>();
        [DataMember] public DreamVolume[] perimeter;
        [DataMember] public DreamArenaAtmosphere atmosphere = new DreamArenaAtmosphere();
        internal DreamArenaMarker Marker(DreamArenaMarkerKind kind) => markers.Single(m => m.kind == kind);
    }
    internal sealed class DreamArenaAsset
    {
        internal readonly string id;
        // Conservative footprint includes the whole scaled native collider, not just its pivot.
        internal readonly float radius;
        internal readonly float modelScale;
        internal readonly int weight;
        internal readonly bool solid;
        internal DreamArenaAsset(string id, float radius, bool solid, float modelScale = 1, int weight = 1)
        { this.id = id; this.radius = radius; this.solid = solid; this.modelScale = modelScale; this.weight = weight; }
    }
    internal static class DreamArenaPlanner
    {
        internal const int GeneratorVersion = 1;
        internal const float HalfExtent = 54, Bottom = -10, Top = 18, CorridorHalfWidth = 5;
        internal static readonly DreamArenaAsset[] Assets = {
            new DreamArenaAsset("Birch1", 4.2f, true, .65f, 4), new DreamArenaAsset("FirTree", 3, true),
            new DreamArenaAsset("rock4_forest", 5, true, .22f, 2), new DreamArenaAsset("rock4_coast", 5, true, .22f, 2),
            new DreamArenaAsset("Bush01", 2, false, weight: 5)
        };
        internal static DreamArenaAsset Asset(string id) => Assets.SingleOrDefault(a => a.id == id)
            ?? throw new InvalidDataException("Unapproved arena decoration: " + id);
        private static DreamPoint P(float x, float y, float z) => DreamFloorPlanner.P(x, y, z);
        internal static DreamVolume[] Perimeter() => new[] {
            new DreamVolume { min = P(-56, Bottom, -56), max = P(-54, Top, 56) },
            new DreamVolume { min = P(54, Bottom, -56), max = P(56, Top, 56) },
            new DreamVolume { min = P(-56, Bottom, -56), max = P(56, Top, -54) },
            new DreamVolume { min = P(-56, Bottom, 54), max = P(56, Top, 56) },
            // A lid closes the volume even for configurable aerial Shift or flight.
            new DreamVolume { min = P(-56, Top, -56), max = P(56, Top + 2, 56) }
        };
        internal static DreamFloorLayout Generate(int seed, int floor)
        {
            var arena = new DreamArenaLayout { perimeter = Perimeter() };
            void Marker(DreamArenaMarkerKind kind, float x, float z, float radius, float blend)
                => arena.markers.Add(new DreamArenaMarker { kind = kind, position = P(x, 0, z), radius = radius, blend = blend });
            Marker(DreamArenaMarkerKind.PlayerSpawn, 0, -43, 5, 9);
            Marker(DreamArenaMarkerKind.ArenaCenter, 0, 0, 16, 10);
            Marker(DreamArenaMarkerKind.BossSpawn, 0, 0, 16, 10);
            Marker(DreamArenaMarkerKind.Exit, 0, 43, 6, 9);
            Marker(DreamArenaMarkerKind.Wake, 3, 43, 3, 8);
            var layout = new DreamFloorLayout { version = 2, kind = DreamFloorKind.Arena, arena = arena,
                dungeon = null, seed = seed, floor = floor,
                bounds = new DreamVolume { min = P(-HalfExtent, Bottom, -HalfExtent), max = P(HalfExtent, Top, HalfExtent) },
                spawn = P(0, .2f, -43), next = P(0, .1f, 43), wake = P(3, .1f, 43) };
            DreamExitPropCatalog.Current.Plan(layout, null);
            var terrain = DreamArenaTerrain.Build(layout);
            var random = new DreamRandom(unchecked((ulong)(uint)seed ^ ((ulong)(uint)floor << 32) ^ 0xA82D3D431C8569B1UL));
            float Unit() => random.Next(1000000) / 1000000f;
            // Cluster centres and density variation prevent a regular forest grid.
            var clusters = Enumerable.Range(0, 12).Select(_ => P(Unit() * 94 - 47, 0, Unit() * 94 - 47)).ToArray();
            int totalWeight = Assets.Sum(asset => asset.weight);
            for (int attempt = 0; attempt < 2200 && arena.decorations.Count < 120; attempt++)
            {
                int ticket = random.Next(totalWeight); var asset = Assets[0];
                foreach (var option in Assets) { ticket -= option.weight; if (ticket < 0) { asset = option; break; } }
                var cluster = clusters[random.Next(clusters.Length)];
                var p = P(cluster.x + (Unit() + Unit() - 1) * 19, 0, cluster.z + (Unit() + Unit() - 1) * 19);
                var scale = .65f + Unit() * .35f;
                float radius = asset.radius * scale;
                if (!PlacementAllowed(arena, p, radius) || terrain.Gradient(p.x, p.z) > .3f) continue;
                if (arena.decorations.Any(d => Distance(p, d.position) < radius + Asset(d.prefab).radius * d.scale + 1)) continue;
                p.y = terrain.Height(p.x, p.z) - .05f;
                arena.decorations.Add(new DreamArenaDecoration { prefab = asset.id, position = p, yaw = Unit() * 360, scale = scale });
            }
            Validate(layout, terrain); return layout;
        }
        internal static float Distance(DreamPoint a, DreamPoint b)
            => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));
        internal static bool PlacementAllowed(DreamArenaLayout arena, DreamPoint point, float radius)
            => Math.Abs(point.x) + radius < HalfExtent - 1 && Math.Abs(point.z) + radius < HalfExtent - 1
                && Math.Abs(point.x) > CorridorHalfWidth + radius
                && arena.markers.All(m => Distance(m.position, point) > m.radius + radius + 2);
        internal static bool Equal(DreamPoint a, DreamPoint b) => Math.Abs(a.x - b.x) < .001f && Math.Abs(a.y - b.y) < .001f && Math.Abs(a.z - b.z) < .001f;
        internal static void Validate(DreamFloorLayout layout)
        {
            Validate(layout, null);
        }
        private static void Validate(DreamFloorLayout layout, DreamArenaTerrain terrain)
        {
            ValidateStructure(layout);
            ValidateGeometry(layout, terrain);
        }
        internal static void ValidateStructure(DreamFloorLayout layout)
        {
            using var timing = DreamPersistenceMetrics.Measure(DreamPersistenceStage.Structure);
            var a = layout?.arena;
            if (layout == null || layout.version != 2 || layout.kind != DreamFloorKind.Arena || layout.floor < 1
                || a == null || a.generator != GeneratorVersion || a.preset != "misty-meadow"
                || layout.dungeon != null || layout.generator != 0 || layout.catalog != 0 || layout.rooms != null || layout.caps != null
                || layout.exit != 0 || layout.rejected != 0 || layout.attempt != 0
                || layout.spawnPointVersion != 0 || layout.spawnPointHash != null || layout.nextMarker != null || layout.wakeMarker != null
                || layout.exitPropVersion != 0 && layout.exitPropVersion != DreamExitPropCatalog.CandlePresentationVersion
                || layout.nextRoom != 0 || layout.wakeRoom != 0 || layout.nextYaw != 0 || layout.wakeYaw != 0
                || layout.spawnRoom != 0 || layout.spawnMarker != null || layout.spawnYaw != 0
                || a.width != 120 || a.length != 120 || a.cell != 2 || a.amplitude != 1.6f || a.wavelength != 36 || a.octaves != 3 || a.maxGradient != .55f
                || a.markers == null || a.markers.Count != 5 || a.decorations == null || a.decorations.Count > 120
                || a.perimeter == null || a.perimeter.Length != 5 || layout.bounds == null
                || !Equal(layout.bounds.min, P(-HalfExtent, Bottom, -HalfExtent)) || !Equal(layout.bounds.max, P(HalfExtent, Top, HalfExtent)))
                throw new InvalidDataException("Unsupported or damaged arena layout.");
            DreamExitPropCatalog.ValidateSaved(layout);
            var kinds = new HashSet<DreamArenaMarkerKind>();
            foreach (var m in a.markers)
                if (m == null || !Enum.IsDefined(typeof(DreamArenaMarkerKind), m.kind) || !kinds.Add(m.kind)
                    || !m.position.Finite || m.position.y != 0 || Math.Abs(m.position.x) > 43 || Math.Abs(m.position.z) > 43
                    || !DreamPoint.FiniteValue(m.radius) || !DreamPoint.FiniteValue(m.blend) || m.radius < 3 || m.radius > 16 || m.blend < 8 || m.blend > 10)
                    throw new InvalidDataException("Invalid arena marker.");
            var center = a.Marker(DreamArenaMarkerKind.ArenaCenter); var boss = a.Marker(DreamArenaMarkerKind.BossSpawn);
            if (!Equal(center.position, P(0, 0, 0)) || center.radius != 16 || !Equal(boss.position, center.position) || boss.radius != 16
                || !Equal(layout.spawn, DreamFloorPlanner.Add(a.Marker(DreamArenaMarkerKind.PlayerSpawn).position, P(0, .2f, 0)))
                || !Equal(layout.next, DreamFloorPlanner.Add(a.Marker(DreamArenaMarkerKind.Exit).position, P(0, .1f, 0)))
                || !Equal(layout.wake, DreamFloorPlanner.Add(a.Marker(DreamArenaMarkerKind.Wake).position, P(0, .1f, 0)))
                || layout.spawn.z > -38 || layout.next.z < 38 || Math.Abs(layout.spawn.x) > 1 || Math.Abs(layout.next.x) > 1)
                throw new InvalidDataException("Changed arena anchors.");
            var expected = Perimeter();
            for (int i = 0; i < expected.Length; i++)
                if (a.perimeter[i] == null || !Equal(a.perimeter[i].min, expected[i].min) || !Equal(a.perimeter[i].max, expected[i].max))
                    throw new InvalidDataException("Open arena perimeter.");
            var atmosphere = a.atmosphere; var canonical = new DreamArenaAtmosphere();
            if (atmosphere == null || atmosphere.id != canonical.id || !Equal(atmosphere.sky, canonical.sky) || !Equal(atmosphere.fog, canonical.fog)
                || !Equal(atmosphere.ambient, canonical.ambient) || atmosphere.fogDensity != canonical.fogDensity || atmosphere.edgeDensity != canonical.edgeDensity
                || atmosphere.lightIntensity != canonical.lightIntensity) throw new InvalidDataException("Invalid arena atmosphere.");
            foreach (var d in a.decorations)
            {
                if (d == null || !d.position.Finite || !DreamPoint.FiniteValue(d.scale) || d.scale < .65f || d.scale > 1
                    || !DreamPoint.FiniteValue(d.yaw) || d.yaw < 0 || d.yaw >= 360) throw new InvalidDataException("Invalid arena decoration.");
                Asset(d.prefab);
            }
        }
        internal static void ValidateGeometry(DreamFloorLayout layout, DreamArenaTerrain terrain = null)
        {
            DreamPersistenceMetrics.FullChecks++;
            using var timing = DreamPersistenceMetrics.Measure(DreamPersistenceStage.Full);
            var a = layout.arena;
            terrain = terrain ?? DreamArenaTerrain.Build(layout);
            terrain.Validate(a.maxGradient);
            foreach (var m in a.markers)
                for (int x = -(int)m.radius; x <= m.radius; x += 2) for (int z = -(int)m.radius; z <= m.radius; z += 2)
                    if (x * x + z * z <= m.radius * m.radius && Math.Abs(terrain.Height(m.position.x + x, m.position.z + z) - m.position.y) > .01f)
                        throw new InvalidDataException("Unsafe arena platform.");
            for (int i = 0; i < a.decorations.Count; i++)
            {
                var d = a.decorations[i];
                if (d == null || !d.position.Finite || !DreamPoint.FiniteValue(d.scale) || d.scale < .65f || d.scale > 1
                    || !DreamPoint.FiniteValue(d.yaw) || d.yaw < 0 || d.yaw >= 360) throw new InvalidDataException("Invalid arena decoration.");
                var asset = Asset(d.prefab); float radius = asset.radius * d.scale;
                if (!PlacementAllowed(a, d.position, radius) || terrain.Gradient(d.position.x, d.position.z) > .3f
                    || Math.Abs(d.position.y - terrain.Height(d.position.x, d.position.z) + .05f) > .001f)
                    throw new InvalidDataException("Blocked arena clearance.");
                for (int j = 0; j < i; j++)
                    if (Distance(d.position, a.decorations[j].position) < radius + Asset(a.decorations[j].prefab).radius * a.decorations[j].scale + 1)
                        throw new InvalidDataException("Overlapping arena decorations.");
            }
        }
    }
}
