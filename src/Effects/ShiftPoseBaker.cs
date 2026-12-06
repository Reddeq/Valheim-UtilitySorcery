using System.Collections.Generic;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // Equipment may have very generous or stale culling bounds (especially
    // animated cloaks). Bake in renderer space first; validate the real pose
    // against the actor rather than trying to match those culling bounds.
    internal static class ShiftPoseBaker
    {
        internal static bool ValidEquipmentPose(Bounds world, Vector3 actorCenter)
        {
            var size = world.size;
            float largest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            float distance = (world.center - actorCenter).sqrMagnitude;
            return !float.IsNaN(largest) && !float.IsInfinity(largest)
                && largest > .001f && largest <= 6f
                && !float.IsNaN(distance) && !float.IsInfinity(distance) && distance <= 9f;
        }

        internal static bool Bake(SkinnedMeshRenderer skin, Mesh mesh, Transform actor, bool body,
            List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents)
        {
            if (body)
                return OdinSpectralPresence.BakeSkinPose(skin, mesh, actor, vertices, normals, tangents, out _, out _);

            // BakeMesh(false) returns a snapshot relative to the renderer
            // transform. In contrast to the body rig, do not choose a larger
            // or translated candidate merely because it matches padded bounds.
            skin.BakeMesh(mesh, false);
            mesh.RecalculateBounds();
            var world = skin.transform.localToWorldMatrix;
            var center = actor.position + Vector3.up;
            if (mesh.vertexCount != 0 && ValidEquipmentPose(OdinSpectralPresence.WorldBounds(mesh.bounds, world), center))
            {
                var matrix = actor.worldToLocalMatrix * world;
                var normalMatrix = matrix.inverse.transpose;
                mesh.GetVertices(vertices);
                mesh.GetNormals(normals);
                mesh.GetTangents(tangents);
                for (int i = 0; i < vertices.Count; i++) vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                for (int i = 0; i < normals.Count; i++) normals[i] = normalMatrix.MultiplyVector(normals[i]).normalized;
                for (int i = 0; i < tangents.Count; i++)
                {
                    var t = tangents[i];
                    var v = matrix.MultiplyVector(new Vector3(t.x, t.y, t.z)).normalized;
                    tangents[i] = new Vector4(v.x, v.y, v.z, t.w * (matrix.determinant < 0f ? -1f : 1f));
                }
                mesh.SetVertices(vertices);
                if (normals.Count == vertices.Count) mesh.SetNormals(normals);
                if (tangents.Count == vertices.Count) mesh.SetTangents(tangents);
                mesh.RecalculateBounds();
                if (ValidEquipmentPose(OdinSpectralPresence.WorldBounds(mesh.bounds, actor.localToWorldMatrix), center))
                {
                    PlayerVisualCollector.Report(skin, "baked equipment pose");
                    return true;
                }
            }

            // Preserve the established multi-space bake for unusual rigs.
            bool ok = OdinSpectralPresence.BakeSkinPose(skin, mesh, actor, vertices, normals, tangents, out _, out _);
            PlayerVisualCollector.Report(skin, ok ? "baked fallback pose" : "rejected baked pose");
            return ok;
        }
    }
}
