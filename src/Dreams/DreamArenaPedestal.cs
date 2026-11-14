using System;
using Jotunn.Managers;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Local arena geometry only. Keep the saved exit anchor and its interaction
    // component in place; raise just the prop and its existing targeting capsule.
    internal static class DreamArenaPedestal
    {
        internal const string Prefab = "blackmarble_base_1";
        internal const float Height = .8f, Footprint = 1.2f;
        internal static DreamPoint Scale(DreamPoint size)
        {
            if (!size.Finite || size.x <= 0 || size.y <= 0 || size.z <= 0)
                throw new ArgumentOutOfRangeException(nameof(size));
            float horizontal = Footprint / Math.Max(size.x, size.z);
            return DreamFloorPlanner.P(horizontal, Height / size.y, horizontal);
        }
        internal static float Lift(float ground, float anchor)
        {
            if (!DreamPoint.FiniteValue(ground) || !DreamPoint.FiniteValue(anchor))
                throw new ArgumentOutOfRangeException(nameof(ground));
            return ground + Height - anchor;
        }
        internal static DreamPoint Offset(DreamPoint min, DreamPoint top, DreamPoint scale, float ground)
            => DreamFloorPlanner.P(-top.x * scale.x, ground - min.y * scale.y, -top.z * scale.z);

        internal static void Mount(GameObject marker, float groundHeight)
        {
            var hit = marker.GetComponent<CapsuleCollider>();
            if (!hit) throw new InvalidOperationException("Arena exit has no targeting capsule.");
            float lift = Lift(groundHeight, marker.transform.localPosition.y);
            int propChildren = marker.transform.childCount;
            for (int i = 0; i < propChildren; i++)
                marker.transform.GetChild(i).localPosition += Vector3.up * lift;
            hit.center += Vector3.up * lift;
            if (ZNet.instance && ZNet.instance.IsDedicated()) return;
            var prefab = PrefabManager.Instance.GetPrefab(Prefab);
            if (!prefab) throw new InvalidOperationException("Vanilla arena pedestal unavailable: " + Prefab);
            // Keep exits passable: a new solid base could obstruct an old checkpoint.
            // Project meshes only, never Piece, WearNTear or ZNetView.
            // The pedestal is a sibling of the spinning totem/candle visual.
            var pedestal = DreamGeometry.Project(prefab.transform, marker.transform, solid: false);
            pedestal.name = "Dream arena exit pedestal";
            var bounds = Measure(pedestal.transform, marker.transform);
            var top = marker.transform.InverseTransformPoint(pedestal.transform.TransformPoint(Top(prefab.transform)));
            var scale = Scale(new Vector3(bounds.size.x, top.y - bounds.min.y, bounds.size.z));
            pedestal.transform.localScale = Vector3.Scale(pedestal.transform.localScale, scale);
            pedestal.transform.localPosition = Offset(bounds.min, top, scale, groundHeight - marker.transform.localPosition.y);
        }
        private static Vector3 Top(Transform prefab)
        {
            // This vanilla plinth flares on one side. Its usable top is offset from
            // the full mesh bounds; center the prop on the authored top snap points.
            var sum = Vector3.zero; int count = 0;
            foreach (var point in prefab.GetComponentsInChildren<Transform>(true))
                if (point.name.StartsWith("$hud_snappoint_top", StringComparison.Ordinal))
                { sum += prefab.InverseTransformPoint(point.position); count++; }
            if (count == 0) throw new InvalidOperationException("Vanilla arena pedestal top snap points unavailable.");
            return sum / count;
        }
        private static Bounds Measure(Transform pedestal, Transform anchor)
        {
            bool found = false; var bounds = new Bounds();
            foreach (var filter in pedestal.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh) continue;
                var local = filter.sharedMesh.bounds;
                for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
                {
                    var corner = local.center + Vector3.Scale(local.extents, new Vector3(x, y, z));
                    var point = anchor.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                    else bounds.Encapsulate(point);
                }
            }
            if (!found) throw new InvalidOperationException("Arena pedestal has no measurable geometry.");
            return bounds;
        }
    }
}
