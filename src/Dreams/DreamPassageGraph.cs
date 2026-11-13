using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Floor-local geometry, derived only from persisted placements and catalog ports.
    // Indices identify placed instances, never templates. Edges identify physical ports.
    internal sealed class DreamPassage
    {
        internal string Id;
        internal int A, B, Turn;
        internal DreamPoint Center;
        internal DreamPoint WorldCenter;
        internal float Width, Height;
        internal bool VeilAllowed = true;
        internal DreamPoint Normal => DreamFloorPlanner.Direction(Turn);
        internal int Other(int section) => section == A ? B : A;
        internal DreamPoint Local(DreamPoint point) => DreamFloorPlanner.Rotate(DreamFloorPlanner.Sub(point, Center), -Turn);
        internal float Side(DreamPoint point) => Local(point).z;

        // Feet cross the plane; the upright capsule must overlap its bounded opening.
        // Radius alone never marks an approached doorway as crossed.
        internal bool Crosses(DreamPoint before, DreamPoint after, float radius, float height)
        {
            if (!before.Finite || !after.Finite || radius <= 0 || height < radius * 2) return false;
            var a = Local(before); var b = Local(after);
            if (a.z == b.z || a.z * b.z > 0) return false;
            float t = -a.z / (b.z - a.z);
            float x = a.x + (b.x - a.x) * t, y = a.y + (b.y - a.y) * t;
            const float tolerance = .06f;
            return Math.Abs(x) <= Width / 2 + radius + tolerance
                && y + height > -Height / 2 + tolerance && y < Height / 2 - tolerance;
        }
    }

    internal sealed class DreamPassageGraph
    {
        internal readonly List<DreamVolume> Sections = new List<DreamVolume>();
        internal readonly List<DreamPassage> Passages = new List<DreamPassage>();
        internal readonly List<List<int>> Adjacent = new List<List<int>>();
        internal readonly Dictionary<string, int> ById = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<(int, int), List<int>> cells = new Dictionary<(int, int), List<int>>();
        private int[] distance, next;
        private readonly DreamPoint origin;
        internal int Target { get; private set; }
        private const float CellSize = 8;
        private static readonly List<int> Empty = new List<int>();

        internal DreamPassageGraph(DreamFloorLayout layout,DreamPoint origin=default)
        {
            this.origin=origin;
            if (layout.kind != DreamFloorKind.Dungeon) throw new InvalidDataException("Arena has no dungeon passages.");
            foreach (var placement in layout.rooms) AddSection(DreamFloorPlanner.Box(placement));
            for (int i = 1; i < layout.rooms.Count; i++)
            {
                var child = layout.rooms[i]; var parent = layout.rooms[child.parent];
                var port = DreamFloorPlanner.Definition(parent.room).ports[child.parentPort];
                var a = DreamFloorPlanner.Port(parent, child.parentPort); var b = DreamFloorPlanner.Port(child, child.port);
                string id = "r" + child.parent + "p" + child.parentPort + "-r" + i + "p" + child.port;
                if (layout.generator >= 3) Add(id, child.parent, i, a, parent.turn + port.outward, port.width, port.height);
                else
                {
                    // Schema-1/2 adapters are six-metre walkable sections with two doors.
                    bool x = Math.Abs(a.x - b.x) > 1;
                    int link = AddSection(new DreamVolume {
                        min = DreamFloorPlanner.P(Math.Min(a.x,b.x)-(x?0:1.25f),a.y,Math.Min(a.z,b.z)-(x?1.25f:0)),
                        max = DreamFloorPlanner.P(Math.Max(a.x,b.x)+(x?0:1.25f),a.y+3.5f,Math.Max(a.z,b.z)+(x?1.25f:0)) });
                    Add(id + "-a", child.parent, link, a, parent.turn + port.outward, 2.5f, 3.5f);
                    var end = DreamFloorPlanner.Definition(child.room).ports[child.port];
                    Add(id + "-b", i, link, b, child.turn + end.outward, 2.5f, 3.5f);
                }
            }
            int target = layout.generator >= 9 ? layout.nextRoom : layout.exit;
            Target = target;
            for (int i = 0; i < layout.caps.Count; i++)
            {
                var cap = layout.caps[i];
                var placed = DreamEndCaps.Placement(layout.rooms[cap.room], cap.port, layout.catalog, cap.template);
                var definition = DreamFloorPlanner.Definition(placed.room);
                // Zero-footprint wall caps are solid closures, not traversable sections.
                if (definition.size.x <= .05f || definition.size.z <= .05f) continue;
                int section = AddSection(DreamFloorPlanner.Box(placed));
                if (target == layout.rooms.Count + i) Target = section;
                var parent = layout.rooms[cap.room]; var port = DreamFloorPlanner.Definition(parent.room).ports[cap.port];
                Add("r" + cap.room + "p" + cap.port + "-cap" + i, cap.room, section,
                    DreamFloorPlanner.Port(parent,cap.port), parent.turn + port.outward, port.width, port.height, veilAllowed:false);
            }
            Route(Target);
        }

        // Also used by focused graph tests (cycles and parallel physical openings).
        internal DreamPassageGraph() { }
        internal int AddSection(DreamVolume bounds)
        {
            int index = Sections.Count; Sections.Add(bounds); Adjacent.Add(new List<int>());
            for (int x = Cell(bounds.min.x); x <= Cell(bounds.max.x); x++)
            for (int z = Cell(bounds.min.z); z <= Cell(bounds.max.z); z++)
            {
                if (!cells.TryGetValue((x,z),out var list)) cells.Add((x,z),list = new List<int>());
                list.Add(index);
            }
            return index;
        }
        private static int Cell(float coordinate) => (int)Math.Floor(coordinate / CellSize);
        internal void Add(string id, int a, int b, DreamPoint bottom, int turn, float width, float height, bool veilAllowed=true)
        {
            if (!bottom.Finite || width <= 0 || height <= 0) throw new InvalidDataException("Invalid passage geometry: " + id);
            var passage = new DreamPassage { Id = id, A = a, B = b, Turn = (turn % 4 + 4) % 4,
                Center = DreamFloorPlanner.Add(bottom,DreamFloorPlanner.P(0,height/2,0)), Width = width, Height = height, VeilAllowed = veilAllowed };
            passage.WorldCenter=DreamFloorPlanner.Add(origin,passage.Center);
            int index = Passages.Count; ById.Add(id,index); Passages.Add(passage); Adjacent[a].Add(index); Adjacent[b].Add(index);
        }
        internal void Route(int target)
        {
            if (target < 0 || target >= Sections.Count) throw new InvalidDataException("Missing candle section.");
            Target = target; distance = Enumerable.Repeat(-1,Sections.Count).ToArray(); next = Enumerable.Repeat(-1,Sections.Count).ToArray();
            var queue = new Queue<int>(); queue.Enqueue(target); distance[target] = 0;
            while (queue.Count > 0)
            {
                int section = queue.Dequeue();
                foreach (int edge in Adjacent[section])
                {
                    int other = Passages[edge].Other(section);
                    if (distance[other] >= 0) continue;
                    distance[other] = distance[section] + 1; queue.Enqueue(other);
                }
            }
            for (int section = 0; section < Sections.Count; section++)
                foreach (int edge in Adjacent[section].OrderBy(e=>Passages[e].Id,StringComparer.Ordinal))
                    if (distance[section] > 0 && distance[Passages[edge].Other(section)] == distance[section]-1)
                    { next[section] = edge; break; }
        }
        internal int Next(int section) => section >= 0 && section < Sections.Count ? next[section] : -1;
        internal int Distance(int section) => distance[section];
        internal List<int> Nearby(DreamPoint point) => cells.TryGetValue((Cell(point.x),Cell(point.z)),out var found) ? found : Empty;
        internal int Locate(DreamPoint feet, float height, int previous = -1)
        {
            var body = DreamFloorPlanner.Add(feet,DreamFloorPlanner.P(0,height/2,0));
            if (previous >= 0 && Sections[previous].Contains(body,.12f)) return previous;
            foreach (int section in Nearby(body)) if (Sections[section].Contains(body,-.08f)) return section;
            return -1;
        }
        internal static float Squared(DreamPoint a, DreamPoint b)
        { var d=DreamFloorPlanner.Sub(a,b); return d.x*d.x+d.y*d.y+d.z*d.z; }
    }
}
