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

        private static float Largest(Vector3 size) => Mathf.Max(size.x, Mathf.Max(size.y, size.z));
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        internal static bool ValidCreaturePose(Bounds actual, Bounds source, Bounds body)
        {
            var size = Largest(actual.size); var reference = Largest(source.size); var bodySize = Largest(body.size);
            var distance = (actual.center - body.center).sqrMagnitude;
            if (!Finite(size) || !Finite(reference) || !Finite(bodySize) || !Finite(distance)
                || size <= .001f || bodySize <= .001f) return false;
            // Scale the guard to the actual capsule, not the human-specific 6m
            // cap. Allow body-attached geometry such as a troll's club or antlers.
            var saneReference = reference > .001f && reference <= bodySize * 4f;
            var allowedSize = saneReference ? Mathf.Max(bodySize * .5f, reference * 1.6f) : bodySize * 3f;
            var allowedDistance = Mathf.Max(1f, bodySize * 2f);
            return size <= allowedSize && distance <= allowedDistance * allowedDistance;
        }

        internal static bool BakeCreature(SkinnedMeshRenderer skin, Mesh mesh, Transform actor, Bounds bodyBounds,
            List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents)
        {
            // Unity's scale-free baked mesh is in renderer-local space. Transform
            // the actual vertices to actor space, preserving native rig scale and
            // rotation even for creatures much larger/smaller than a player.
            skin.BakeMesh(mesh, false);
            mesh.RecalculateBounds();
            var world = skin.transform.localToWorldMatrix;
            var source = skin.bounds;
            if (mesh.vertexCount == 0 || !ValidCreaturePose(OdinSpectralPresence.WorldBounds(mesh.bounds, world), source, bodyBounds))
            {
                // The native player snapshot already supports unusual rigs by
                // comparing both scale modes and candidate matrices. The same
                // recovery is needed for creature models, using their own bounds.
                var t = skin.transform;
                var candidates = new List<Matrix4x4> { skin.localToWorldMatrix, t.localToWorldMatrix,
                    Matrix4x4.TRS(t.position, t.rotation, Vector3.one), actor.localToWorldMatrix };
                if (skin.rootBone)
                {
                    var bone = skin.rootBone;
                    candidates.Add(bone.localToWorldMatrix);
                    candidates.Add(Matrix4x4.TRS(bone.position, bone.rotation, Vector3.one));
                }
                var best = float.PositiveInfinity; var bestScale = false;
                var reference = Mathf.Max(.001f, Largest(source.size));
                for (int pass = 0; pass < 2; pass++)
                {
                    bool useScale = pass == 1;
                    skin.BakeMesh(mesh, useScale); mesh.RecalculateBounds();
                    if (mesh.vertexCount == 0) continue;
                    foreach (var candidate in candidates)
                    {
                        var actual = OdinSpectralPresence.WorldBounds(mesh.bounds, candidate);
                        if (!ValidCreaturePose(actual, source, bodyBounds)) continue;
                        var score = (actual.center - source.center).magnitude / reference
                            + Mathf.Abs(Mathf.Log(Largest(actual.size) / reference));
                        if (!Finite(score) || score >= best) continue;
                        best = score; world = candidate; bestScale = useScale;
                    }
                }
                if (!Finite(best)) return false;
                skin.BakeMesh(mesh, bestScale); mesh.RecalculateBounds();
                PlayerVisualCollector.Report(skin, "creature departure pose recovered by multi-space bake");
            }
            var matrix = actor.worldToLocalMatrix * world;
            var normalMatrix = matrix.inverse.transpose;
            mesh.GetVertices(vertices); mesh.GetNormals(normals); mesh.GetTangents(tangents);
            for (int i = 0; i < vertices.Count; i++) vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
            for (int i = 0; i < normals.Count; i++) normals[i] = normalMatrix.MultiplyVector(normals[i]).normalized;
            for (int i = 0; i < tangents.Count; i++)
            {
                var t = tangents[i]; var v = matrix.MultiplyVector(new Vector3(t.x, t.y, t.z)).normalized;
                tangents[i] = new Vector4(v.x, v.y, v.z, t.w * (matrix.determinant < 0f ? -1f : 1f));
            }
            mesh.SetVertices(vertices);
            if (normals.Count == vertices.Count) mesh.SetNormals(normals);
            if (tangents.Count == vertices.Count) mesh.SetTangents(tangents);
            mesh.RecalculateBounds();
            var valid = ValidCreaturePose(OdinSpectralPresence.WorldBounds(mesh.bounds, actor.localToWorldMatrix), source, bodyBounds);
            if (valid) PlayerVisualCollector.Report(skin, "creature departure pose captured");
            return valid;
        }
    }
}
