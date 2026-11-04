using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // A separate bounded slope-aware flood; it never assumes the crypt's constant floor Y.
    internal sealed class DreamArenaTraversal
    {
        internal string Failure { get; private set; }
        internal IEnumerator Validate(DreamRoom room, DreamArenaGeometry geometry, DreamPreparationProfile profile)
        {
            if (!geometry.Surface || !geometry.Surface.enabled || geometry.Barriers.Count != 5)
            { Failure = "Missing arena surface or perimeter colliders."; yield break; }
            using (profile.Measure(DreamStage.ArenaValidation))
                for (int i = 0; i < geometry.Barriers.Count; i++)
                {
                    var box = room.Layout.arena.perimeter[i]; var collider = geometry.Barriers[i];
                    if (!collider || !collider.enabled || collider.isTrigger || collider.GetComponent<Renderer>()
                        || Vector3.Distance(collider.center, ((Vector3)box.min + (Vector3)box.max) / 2) > .001f
                        || Vector3.Distance(collider.size, (Vector3)box.max - (Vector3)box.min) > .001f)
                    { Failure = "Incorrect physical arena perimeter."; yield break; }
                    var center = room.transform.position + Vector3.up * 8;
                    var target = room.transform.TransformPoint(collider.center);
                    var direction = (target - center).normalized;
                    if (!profile.ColliderRaycast(collider, new Ray(center, direction), 100))
                    { Failure = "Arena perimeter collider does not block its approach."; yield break; }
                }
            var avatar = Player.m_localPlayer ? Player.m_localPlayer.GetComponent<CapsuleCollider>() : null;
            float radius = avatar ? Mathf.Max(.35f, avatar.radius * Mathf.Abs(avatar.transform.lossyScale.x)) : .5f;
            float height = avatar ? Mathf.Max(1.8f, avatar.height * Mathf.Abs(avatar.transform.lossyScale.y)) : 1.9f;
            int mask = LayerMask.GetMask("piece", "Default", "static_solid", "Default_small", "terrain");
            const int half = 26, size = half * 2 + 1;
            const float step = 2;
            var walk = new bool[size * size]; var heights = new float[walk.Length];
            int Index(int x, int z) => (z + half) * size + x + half;
            for (int z = -half; z <= half; z++)
            {
                using (profile.Measure(DreamStage.ArenaValidation))
                {
                    for (int x = -half; x <= half; x++)
                    {
                        var local = new Vector3(x * step, geometry.Terrain.Height(x * step, z * step), z * step);
                        var start = room.transform.TransformPoint(local) + Vector3.up * 1.5f;
                        if (!profile.Raycast(start, Vector3.down, out var hit, 3, mask, QueryTriggerInteraction.Ignore))
                        { Failure = "Missing arena support at " + local; yield break; }
                        if (hit.collider.GetComponentInParent<DreamRoom>() != room)
                        { Failure = "Foreign geometry on arena surface at " + local; yield break; }
                        if (hit.collider != geometry.Surface) continue; // A tree or boulder is an obstacle.
                        if (hit.normal.y < .87f || Mathf.Abs(hit.point.y - start.y + 1.5f) > .04f)
                        { Failure = "Unsafe arena triangle at " + local; yield break; }
                        var feet = hit.point + Vector3.up * .12f;
                        int index = Index(x, z); heights[index] = feet.y;
                        walk[index] = !profile.CheckCapsule(feet + Vector3.up * radius, feet + Vector3.up * (height - radius), radius, mask, QueryTriggerInteraction.Ignore);
                        if (x * x + z * z <= 49 && !walk[index])
                        { Failure = "Central arena platform is obstructed at " + local; yield break; }
                    }
                }
                if (z % 2 == 0) { profile.ObserveFrame(); yield return null; }
            }
            using (profile.Measure(DreamStage.Connectivity))
            {
                var spawn = room.Layout.spawn;
                int sx = (int)Math.Round(spawn.x / step), sz = (int)Math.Round(spawn.z / step);
                int first = Index(sx, sz);
                if (!walk[first]) { Failure = "Arena entry has no capsule clearance."; yield break; }
                var reached = new bool[walk.Length]; var queue = new Queue<int>(); reached[first] = true; queue.Enqueue(first);
                while (queue.Count != 0)
                {
                    int current = queue.Dequeue(), x = current % size, z = current / size;
                    void Visit(int nx, int nz)
                    {
                        if (nx < 0 || nz < 0 || nx >= size || nz >= size) return;
                        int next = nz * size + nx;
                        if (!reached[next] && walk[next] && Math.Abs(heights[next] - heights[current]) < 1.1f)
                        { reached[next] = true; queue.Enqueue(next); }
                    }
                    Visit(x - 1, z); Visit(x + 1, z); Visit(x, z - 1); Visit(x, z + 1);
                }
                foreach (var marker in room.Layout.arena.markers)
                {
                    bool near = false;
                    for (int z = -half; z <= half && !near; z++) for (int x = -half; x <= half; x++)
                        if (reached[Index(x, z)] && DreamArenaPlanner.Distance(marker.position, DreamFloorPlanner.P(x * step, 0, z * step)) < 2.5f)
                        { near = true; break; }
                    if (!near) { Failure = "Unreachable arena marker: " + marker.kind; yield break; }
                }
            }
            using (profile.Measure(DreamStage.ExitValidation))
            {
                // Continuous capsule sweep checks the guaranteed approach between samples.
                var start = room.transform.position + new Vector3(0, .12f, -43);
                if (Physics.CapsuleCast(start + Vector3.up * radius, start + Vector3.up * (height - radius), radius,
                    Vector3.forward, 83, mask, QueryTriggerInteraction.Ignore))
                    Failure = "The continuous entry-to-exit approach is blocked.";
            }
        }
    }
}
