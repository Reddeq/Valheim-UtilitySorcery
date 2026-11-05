using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // One bounded physical flood test per floor, during protected entry, never every frame.
    internal static class DreamFloorTraversal
    {
        private static string Path(Collider collider)
        {
            var names = new List<string>(); var node = collider.transform;
            for (int i = 0; node && i < 8; i++, node = node.parent) names.Add(node.name);
            names.Reverse(); return string.Join("/", names) + " [" + collider.GetType().Name + "]";
        }
        private static string Probe(Vector3 feet, float radius, float height, int mask)
        {
            var hits = Physics.RaycastAll(feet + Vector3.up * 1.5f, Vector3.down, 4, mask, QueryTriggerInteraction.Ignore)
                .OrderBy(h => h.distance).ToArray();
            var rays = hits.Take(4).Select(h => Path(h.collider) + " y=" + h.point.y);
            var standing = hits.Length > 0 ? hits[0].point + Vector3.up * .05f : feet;
            var blockers = Physics.OverlapCapsule(standing + Vector3.up * radius, standing + Vector3.up * (height - radius), radius, mask, QueryTriggerInteraction.Ignore)
                .Take(4).Select(Path);
            return "floor=[" + string.Join("; ", rays) + "] blockers=[" + string.Join("; ", blockers) + "]";
        }
        internal static (float radius,float height) Body()
        {
            var model=Player.m_localPlayer ? Player.m_localPlayer.gameObject : ZNetScene.instance ? ZNetScene.instance.GetPrefab("Player") : null;
            var avatar=model?model.GetComponent<CapsuleCollider>():null;
            return (avatar?Math.Max(.3f,avatar.radius):.35f,avatar?Math.Max(1.8f,avatar.height):1.8f);
        }
        // A platform can be high above the entrance while each intervening step is
        // small. Physics supplies standing samples; connectivity uses local rises.
        internal static HashSet<(int x,int z)> Connected(IReadOnlyDictionary<(int x,int z),Vector3> walk,(int x,int z) start)
        {
            var reached=new HashSet<(int x,int z)>();
            if(!walk.ContainsKey(start))return reached;
            var queue=new Queue<(int x,int z)>();queue.Enqueue(start);reached.Add(start);
            var offsets=new[]{(1,0),(-1,0),(0,1),(0,-1)};
            while(queue.Count>0)
            {
                var key=queue.Dequeue();
                foreach(var offset in offsets)
                {
                    var next=(key.x+offset.Item1,key.z+offset.Item2);
                    if(!reached.Contains(next) && walk.TryGetValue(next,out var point) && Math.Abs(point.y-walk[key].y)<.35f)
                    {reached.Add(next);queue.Enqueue(next);}
                }
            }
            return reached;
        }
        internal static bool Validate(DreamRoom room, out string failure, DreamPreparationProfile profile = null, Action<List<Vector3>> reachable = null, float minimumRadius = 0)
        {
            profile = profile ?? new DreamPreparationProfile(room.Layout);
            using (profile.Measure(DreamStage.CapsValidation))
                if (!DreamEndCaps.Validate(room, out failure, profile))
                {failure+="; seed="+room.Layout.seed+" generator="+room.Layout.generator+" catalog="+room.Layout.catalog;return false;}
            const float step = .325f;
            int missing = 0, foreign = 0, slope = 0, elevation = 0, blocked = 0;
            var body=Body();float radius=Math.Max(body.radius,minimumRadius);float height=body.height;
            var layout = room.Layout;
            var origin = room.transform.position;
            int mask = LayerMask.GetMask("piece", "Default", "static_solid", "Default_small", "terrain");
            var walk = new Dictionary<(int x, int z), Vector3>();
            using (profile.Measure(DreamStage.Grid))
            {
                var owned = new HashSet<Collider>(room.GetComponentsInChildren<Collider>(true));
                var grid = new DreamTraversalGrid(layout);
                foreach (var key in grid.Points())
                {
                    int x = key.x, z = key.z; var local = new Vector3(x * step, .2f, z * step);
                    var start = origin + local + Vector3.up * 1.5f;
                    if (!profile.Raycast(start, Vector3.down, out var floor, 4, mask, QueryTriggerInteraction.Ignore)) { missing++; continue; }
                    if (!owned.Contains(floor.collider)) { foreign++; continue; }
                    if (floor.normal.y < .7f) { slope++; continue; }
                    if (layout.generator<8 && Math.Abs(floor.point.y - origin.y) > .5f) { elevation++; continue; }
                    var feet = floor.point + Vector3.up * .05f;
                    if (profile.CheckCapsule(feet + Vector3.up * radius, feet + Vector3.up * (height - radius), radius, mask, QueryTriggerInteraction.Ignore)) { blocked++; continue; }
                    walk.Add((x, z), feet);
                }
            }
            var startKey = ((int)Math.Round(layout.spawn.x / step), (int)Math.Round(layout.spawn.z / step));
            string Summary() => "seed=" + layout.seed + " walk=" + walk.Count + " missing=" + missing + " foreign=" + foreign
                + " slope=" + slope + " elevation=" + elevation + " blocked=" + blocked + " capsule=" + radius + "/" + height;
            if (!walk.ContainsKey(startKey))
            { failure = "Spawn has no walkable sample; " + Summary() + "; " + Probe(origin + (Vector3)layout.spawn, radius, height, mask); return false; }
            HashSet<(int x,int z)> reached=null;
            bool Near(DreamPoint p, float range)
            {
                Vector3 target = origin + (Vector3)p;
                foreach (var key in reached) if (Vector3.Distance(walk[key], target) < range) return true;
                return false;
            }
            using (profile.Measure(DreamStage.Connectivity))
            {
                reached=Connected(walk,startKey);

                foreach (var placement in layout.rooms)
                {
                    var box = DreamFloorPlanner.Box(placement); bool connected = false;
                    foreach (var key in reached) if (box.Contains(walk[key] - origin)) { connected = true; break; }
                    if (!connected)
                    { failure = "Unreachable room=" + layout.rooms.IndexOf(placement) + " id=" + placement.room + " reached=" + reached.Count + "; " + Summary() + "; " + Probe(origin + DreamFloorPlanner.Add(placement.position, DreamFloorPlanner.P(0, DreamFloorPlanner.Definition(placement.room).ports[0].point.y + .2f, 0)), radius, height, mask); return false; }
                }
                for (int i = 1; i < layout.rooms.Count; i++)
                {
                    var placement = layout.rooms[i];
                    if (!Near(DreamFloorPlanner.Port(placement, placement.port), 2.2f)
                        || !Near(DreamFloorPlanner.Port(layout.rooms[placement.parent], placement.parentPort), 2.2f))
                    { failure = "Unreachable portal at room=" + i + " reached=" + reached.Count + "; " + Summary() + "; " + Probe(origin + DreamFloorPlanner.Add(placement.position, DreamFloorPlanner.P(0, DreamFloorPlanner.Definition(placement.room).ports[0].point.y + .2f, 0)), radius, height, mask); return false; }
                }
            }
            using (profile.Measure(DreamStage.ExitValidation))
            {
                if (!Near(layout.next, 2.5f) || !Near(layout.wake, 2.5f))
                { failure = "Unreachable exit anchors; nextDistance=" + reached.Min(k => Vector3.Distance(walk[k], origin + (Vector3)layout.next)) + " wakeDistance=" + reached.Min(k => Vector3.Distance(walk[k], origin + (Vector3)layout.wake)) + " reached=" + reached.Count + "; " + Summary() + "; " + Probe(origin + (Vector3)layout.next, radius, height, mask); return false; }
                reachable?.Invoke(reached.OrderBy(k => k.x).ThenBy(k => k.z).Select(k => walk[k]).ToList());
                return true;
            }
        }
    }
}
