using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamMarkerType { Loot, Enemy, Merchant, Craftsman, Exit }

    [DataContract]
    internal sealed class DreamSpawnMarkerData
    {
        [DataMember(IsRequired = true, Order = 0)] public string id;
        // Read legacy single-type records, but never write them from the catalog exporter.
        [DataMember(EmitDefaultValue = false, Order = 1)] public string type;
        [DataMember(EmitDefaultValue = false, Order = 1)] public string[] types;
        [DataMember(IsRequired = true, Order = 2)] public float[] position;
        [DataMember(IsRequired = true, Order = 3)] public float yaw;
        internal string[] Types => types ?? (type == null ? null : new[] { type });
        internal bool Allows(DreamMarkerType kind) => Array.IndexOf(Types, kind.ToString()) >= 0;
        internal DreamMarkerType Kind => (DreamMarkerType)Enum.Parse(typeof(DreamMarkerType), Types[0]);
        internal string Label => string.Join(" / ", Types);
        internal DreamPoint Point => DreamFloorPlanner.P(position[0], position[1], position[2]);
    }

    [DataContract]
    internal sealed class DreamRoomMarkers
    {
        [DataMember(IsRequired = true, Order = 0)] public string id;
        [DataMember(IsRequired = true, Order = 1)] public List<DreamSpawnMarkerData> markers = new List<DreamSpawnMarkerData>();
    }

    [DataContract]
    internal sealed class DreamSpawnPointCatalog
    {
        internal const ulong LootStream = 0x8EBC6AF09C88C6E3UL, NpcStream = 0xA0761D6478BD642FUL,
            ExitStream = 0xE7037ED1A0B428DBUL, EnemyStream = 0x589965CC75374CC3UL;
        [DataMember(IsRequired = true, Order = 0)] public int version = 2;
        [DataMember(IsRequired = true, Order = 1)] public int roomCatalogVersion = 3;
        [DataMember(IsRequired = true, Order = 2)] public List<DreamRoomMarkers> rooms = new List<DreamRoomMarkers>();
        // Editor files are deliberately never consulted by this lazy production resource.
        private static readonly Lazy<DreamSpawnPointCatalog> current = new Lazy<DreamSpawnPointCatalog>(() =>
        {
            using var stream = typeof(DreamSpawnPointCatalog).Assembly.GetManifestResourceStream("UtilitySorcery.Dreams.SpawnPoints");
            if (stream == null) throw new InvalidDataException("Embedded dream spawn catalog unavailable.");
            using var reader = new StreamReader(stream);
            return Load(reader.ReadToEnd());
        });
        internal static DreamSpawnPointCatalog Current => current.Value;
        // An empty resource is the explicit authoring stage, using generator 8.
        // A nonempty, incomplete production catalog must fail planning, never fall back to physics.
        internal bool Enabled => rooms.Any(r => r.markers.Count > 0);
        internal IEnumerable<DreamSpawnMarkerData> Markers(string room) => rooms.FirstOrDefault(r => r.id == room)?.markers
            ?? Enumerable.Empty<DreamSpawnMarkerData>();
        internal static bool Identifier(string id) => id != null && id.Length <= 128 && Regex.IsMatch(id, "^[A-Za-z0-9_-]+$");
        internal static DreamVolume AuthoringBounds(DreamRoomDefinition definition)
        {
            var size = definition.size;
            // A thin closure's zero footprint does not describe its wall mesh thickness.
            // Use the portal width on collapsed axes for authoring only, without changing geometry.
            if (definition.kind == DreamRoomKind.EndCap)
            {
                if (size.x == 0) size.x = definition.ports[0].width;
                if (size.z == 0) size.z = definition.ports[0].width;
            }
            return new DreamVolume { min = DreamFloorPlanner.P(-size.x/2,-size.y/2,-size.z/2),
                max = DreamFloorPlanner.P(size.x/2,size.y/2,size.z/2) };
        }
        internal void Validate()
        {
            if ((version != 1 && version != 2) || roomCatalogVersion != DreamFloorPlanner.CatalogVersion || rooms == null || rooms.Count > 512)
                throw new InvalidDataException("Unsupported dream spawn catalog version or room count.");
            var roomIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var room in rooms)
            {
                if (room == null || !Identifier(room.id) || !roomIds.Add(room.id) || room.markers == null || room.markers.Count > 256)
                    throw new InvalidDataException("Invalid/duplicate marker room.");
                var definition = DreamCatalogData.ForVersion(roomCatalogVersion).Definition(room.id);
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var marker in room.markers)
                {
                    if (marker == null || !Identifier(marker.id) || !ids.Add(marker.id)
                        || marker.type != null && marker.types != null
                        || marker.Types == null || marker.Types.Length < 1 || marker.Types.Length > 5
                        || marker.Types.Any(t => !Enum.GetNames(typeof(DreamMarkerType)).Contains(t))
                        || marker.Types.Distinct(StringComparer.Ordinal).Count() != marker.Types.Length
                        || marker.position == null || marker.position.Length != 3 || !marker.Point.Finite
                        || !DreamPoint.FiniteValue(marker.yaw) || marker.yaw < 0 || marker.yaw >= 360
                        || !AuthoringBounds(definition).Contains(marker.Point))
                        throw new InvalidDataException("Invalid/duplicate dream marker: " + room.id + "/" + marker?.id);
                }
            }
        }
        internal static DreamSpawnPointCatalog Load(string json)
        {
            if (json == null || Encoding.UTF8.GetByteCount(json) > DreamCodec.MaximumBytes)
                throw new InvalidDataException("Dream marker file exceeds safety limit.");
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            var result = (DreamSpawnPointCatalog)new DataContractJsonSerializer(typeof(DreamSpawnPointCatalog)).ReadObject(stream);
            if (result == null) throw new InvalidDataException("Empty dream spawn catalog.");
            result.Validate();
            result.version = 2;
            // Canonical order also defines all random-selection candidate orders.
            result.rooms = result.rooms.OrderBy(r => r.id, StringComparer.Ordinal).ToList();
            foreach (var room in result.rooms)
            {
                room.markers = room.markers.OrderBy(m => m.id, StringComparer.Ordinal).ToList();
                foreach(var marker in room.markers)
                { marker.types = OrderedTypes(marker.Types); marker.type = null; }
            }
            return result;
        }
        internal static string[] OrderedTypes(IEnumerable<string> types) => types.OrderBy(t => (int)Enum.Parse(typeof(DreamMarkerType),t)).ToArray();
        internal string Json()
        {
            Validate();
            var sorted = new DreamSpawnPointCatalog { version = 2, roomCatalogVersion = roomCatalogVersion,
                rooms = rooms.OrderBy(r => r.id, StringComparer.Ordinal).Select(r => new DreamRoomMarkers { id = r.id,
                    markers = r.markers.OrderBy(m => m.id, StringComparer.Ordinal).Select(m => new DreamSpawnMarkerData {
                        id=m.id, types=OrderedTypes(m.Types), position=m.position, yaw=m.yaw }).ToList() }).ToList() };
            using var stream = new MemoryStream();
            new DataContractJsonSerializer(typeof(DreamSpawnPointCatalog)).WriteObject(stream, sorted);
            return Encoding.UTF8.GetString(stream.ToArray());
        }
        internal string Fingerprint
        {
            get { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(Json()))).Replace("-", ""); }
        }
        internal DreamRandom Random(DreamFloorLayout layout, ulong stream, int lootVersion = 0)
        {
            ulong revision = Convert.ToUInt64(Fingerprint.Substring(0, 16), 16);
            return new DreamRandom(unchecked(((ulong)(uint)layout.floor << 32 | (uint)layout.seed)
                ^ revision ^ (ulong)lootVersion * 0xD6E8FEB86659FD93UL ^ stream));
        }
        internal static float NormalizeYaw(double yaw)
        {
            double angle=yaw%360d;
            if(angle<0)angle+=360d;
            // Half a float ULP at 360. Mono may keep the remainder in higher
            // precision until storing it: a value just below 360 then rounds to
            // the excluded endpoint. Wrap that interval before the float cast.
            return angle>=360d-1d/65536d ? 0f : (float)angle;
        }
        internal List<DreamMarkerPlacement> Points(DreamFloorLayout layout, DreamMarkerType kind)
        {
            var result = new List<DreamMarkerPlacement>();
            for (int i = 0; i < DreamPopulationPlanner.SectionCount(layout); i++)
            {
                // Caps without a selected template exist only during route construction.
                if(i>=layout.rooms.Count && layout.caps[i-layout.rooms.Count].template==null) continue;
                var placed = DreamPopulationPlanner.Placement(layout,i);
                foreach (var marker in Markers(placed.room).Where(m => m.Allows(kind)).OrderBy(m => m.id, StringComparer.Ordinal))
                    result.Add(new DreamMarkerPlacement { room = i, id = marker.id,
                        position = DreamFloorPlanner.Add(placed.position, DreamFloorPlanner.Rotate(marker.Point, placed.turn)),
                        yaw = NormalizeYaw((double)marker.yaw + placed.turn * 90d) });
            }
            return result;
        }
        internal bool PlanExits(DreamFloorLayout layout)
        {
            if(layout.generator>=13) return DreamPopulationPlanner.Plan(layout,this);
            var exits = Points(layout, DreamMarkerType.Exit).Where(p=>layout.generator<12 || p.room!=0).ToList();
            var loot = new HashSet<DreamPoint>(Points(layout,DreamMarkerType.Loot).Select(p=>p.position));
            bool Pair(DreamMarkerPlacement a,DreamMarkerPlacement b) => Separate(a.position,b.position)
                && (layout.generator<11 || layout.floor!=1 || loot.Count-(loot.Contains(a.position)?1:0)-(loot.Contains(b.position)?1:0)>=2);
            var pairs = exits.Where(a => exits.Any(b => Pair(a,b))).ToList();
            if (pairs.Count == 0 || layout.floor == 1 && Points(layout, DreamMarkerType.Loot)
                .Select(p => p.position).Distinct().Count() < 2) return false;
            int farthest = pairs.Max(p => DreamFloorPlanner.Depth(layout, p.room));
            var far = pairs.Where(p => DreamFloorPlanner.Depth(layout, p.room) == farthest).ToList();
            var rng = Random(layout, ExitStream);
            var next = far[rng.Next(far.Count)];
            var wakes = exits.Where(p => Pair(next,p)).ToList();
            var wake = wakes[rng.Next(wakes.Count)];
            if (layout.generator >= 10 && layout.floor == 1 && Points(layout,DreamMarkerType.Loot)
                .Where(p=>!p.position.Equals(next.position) && !p.position.Equals(wake.position))
                .Select(p=>p.position).Distinct().Count()<2) return false;
            layout.spawnPointVersion = layout.generator>=11 ? 2 : 1; layout.spawnPointHash = Fingerprint;
            layout.next = next.position; layout.nextYaw = next.yaw; layout.nextRoom = next.room; layout.nextMarker = next.id;
            layout.wake = wake.position; layout.wakeYaw = wake.yaw; layout.wakeRoom = wake.room; layout.wakeMarker = wake.id;
            return true;
        }
        internal static bool Separate(DreamPoint a, DreamPoint b)
        { var d = DreamFloorPlanner.Sub(a, b); return d.x*d.x + d.y*d.y + d.z*d.z >= 1; }
    }

    internal sealed class DreamMarkerPlacement
    {
        internal int room;
        internal string id;
        internal DreamPoint position;
        internal float yaw;
    }

    // Validate and persist a detached candidate before changing the active editing state.
    internal sealed class DreamMarkerWorkspace
    {
        internal DreamSpawnPointCatalog Data { get; private set; }
        internal readonly string WorkingPath, ExportPath;
        internal DreamMarkerWorkspace(string directory, bool loadWorking = true)
        {
            WorkingPath = Path.Combine(directory, "spawn_points.working.json");
            ExportPath = Path.Combine(directory, "spawn_points.json");
            Data = DreamSpawnPointCatalog.Load(loadWorking && File.Exists(WorkingPath) ? Read(WorkingPath) : DreamSpawnPointCatalog.Current.Json());
        }
        private static string Read(string path)
        {
            if (new FileInfo(path).Length > DreamCodec.MaximumBytes) throw new InvalidDataException("Dream marker file exceeds safety limit.");
            return File.ReadAllText(path);
        }
        internal void Edit(Action<DreamSpawnPointCatalog> edit)
        { var candidate = DreamSpawnPointCatalog.Load(Data.Json()); edit(candidate); Commit(candidate); }
        internal void Cycle(string room, string id) => Edit(catalog =>
        {
            var marker = catalog.Markers(room).Single(m => m.id == id);
            marker.types = new[] { ((DreamMarkerType)(((int)marker.Kind + 1) % 5)).ToString() }; marker.type = null;
        });
        internal void SetTypes(string room,string id,IEnumerable<string> types) => Edit(catalog =>
        {
            var marker=catalog.Markers(room).Single(m=>m.id==id);
            marker.types=types.ToArray();marker.type=null;
        });
        private void Commit(DreamSpawnPointCatalog candidate)
        { var validated = DreamSpawnPointCatalog.Load(candidate.Json()); Write(WorkingPath, validated); Data = validated; }
        internal void Import() => Commit(DreamSpawnPointCatalog.Load(Read(ExportPath)));
        internal void Export() => Write(ExportPath, Data);
        private static void Write(string path, DreamSpawnPointCatalog data)
        {
            var json = data.Json(); DreamSpawnPointCatalog.Load(json);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var file = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            { var bytes = Encoding.UTF8.GetBytes(json); file.Write(bytes, 0, bytes.Length); file.Flush(true); }
            if (File.Exists(path)) File.Replace(path + ".tmp", path, path + ".bak");
            else File.Move(path + ".tmp", path);
        }
    }
}
