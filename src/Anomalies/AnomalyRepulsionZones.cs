using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    internal sealed class AnomalyRepulsionZones
    {
        private const float Radius = 30f;
        private const float SnapshotLifetime = 2f;
        private const int HeaderBytes = sizeof(long);
        private const int CenterBytes = 3 * sizeof(float);
        private const float Diagonal = .70710678f;
        private static readonly Vector3[] EscapeDirections =
        {
            Vector3.forward, Vector3.right, Vector3.back, Vector3.left,
            new Vector3(Diagonal, 0f, Diagonal), new Vector3(-Diagonal, 0f, Diagonal),
            new Vector3(Diagonal, 0f, -Diagonal), new Vector3(-Diagonal, 0f, -Diagonal)
        };
        private List<Vector3> centers = new List<Vector3>();
        private List<Vector3> incoming = new List<Vector3>();
        private float expiresAt;

        internal bool HasCenters => centers.Count != 0;

        internal void Clear() => centers.Clear();

        internal void Refresh(IEnumerable<Vector3> positions, float now)
        {
            centers.Clear();
            centers.AddRange(positions);
            expiresAt = now + SnapshotLifetime;
        }

        internal bool TryThreat(Vector3 point, float now, out Vector3 threat)
        {
            threat = default;
            if (now >= expiresAt) return false;
            int containing = 0;
            foreach (var center in centers)
            {
                if (!((point - center).sqrMagnitude <= Radius * Radius)) continue;
                threat = center;
                containing++;
            }
            if (containing == 0) return false;
            if (containing > 1) threat = point - OverlapEscape(point);
            // Native Flee ignores height when choosing its direction.
            if (point.x == threat.x && point.z == threat.z) threat -= Vector3.right;
            return true;
        }

        private Vector3 OverlapEscape(Vector3 point)
        {
            float shortest = float.PositiveInfinity;
            var escape = EscapeDirections[0];
            foreach (var direction in EscapeDirections)
            {
                float exit = 0f;
                foreach (var center in centers)
                {
                    var delta = point - center;
                    var remaining = Radius * Radius - delta.sqrMagnitude;
                    if (!(remaining >= 0f)) continue;
                    var along = delta.x * direction.x + delta.z * direction.z;
                    exit = Math.Max(exit, (float)Math.Sqrt(along * along + remaining) - along);
                }
                // Stable tie-break prevents reversing at the midpoint of two zones.
                if (exit >= shortest) continue;
                shortest = exit;
                escape = direction;
            }
            return escape;
        }

        internal static ZPackage Snapshot(long world, IReadOnlyList<Vector3> positions)
        {
            var packet = new ZPackage();
            packet.Write(world);
            for (int i = 0; i < positions.Count; i++) packet.Write(positions[i]);
            return packet;
        }

        internal bool ApplySnapshot(ZPackage packet, long world, float now)
        {
            int size = packet.Size() - packet.GetPos();
            if (size < HeaderBytes || (size - HeaderBytes) % CenterBytes != 0 || packet.ReadLong() != world) return false;
            incoming.Clear();
            while (packet.GetPos() < packet.Size())
            {
                var center = packet.ReadVector3();
                if (!OdinCircleSelection.Finite(center)) return false;
                incoming.Add(center);
            }
            var previous = centers;
            centers = incoming;
            incoming = previous;
            expiresAt = now + SnapshotLifetime;
            return true;
        }
    }
}
