using System;
using System.Linq;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Localization;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamNpcVisual
    {
        internal static string NameToken(DreamEncounterKind kind) => kind == DreamEncounterKind.Merchant
            ? SorceryLocalizationKeys.Dreams.MerchantName : SorceryLocalizationKeys.Dreams.CraftsmanName;
        internal static string PrefabName(DreamEncounterKind kind) => kind == DreamEncounterKind.Merchant ? "Skeleton" : "Troll";
        internal static string IdleName(DreamEncounterKind kind) => kind == DreamEncounterKind.Merchant ? "Idle" : "Idle_Breathing";

        internal static float Scale(DreamEncounterKind kind, float height)
        {
            if (!DreamPoint.FiniteValue(height) || height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            return kind == DreamEncounterKind.Merchant ? 1 : Math.Min(1, 1.85f / height);
        }
        internal static float Radius(DreamPoint size)
        {
            if (!size.Finite || size.x <= 0 || size.y <= 0 || size.z <= 0) throw new ArgumentOutOfRangeException(nameof(size));
            return Math.Min(size.y, Math.Max(size.x, size.z)) * .5f;
        }
        internal static void Create(DreamEncounterKind kind, Transform anchor)
        {
            if (kind != DreamEncounterKind.Merchant && kind != DreamEncounterKind.Craftsman) throw new ArgumentOutOfRangeException(nameof(kind));
            var prefab = PrefabManager.Instance.GetPrefab(PrefabName(kind));
            if (!prefab) throw new InvalidOperationException("Vanilla dream NPC prefab unavailable: " + PrefabName(kind));
            var source = prefab.GetComponentsInChildren<Animator>().FirstOrDefault(a => a.gameObject.activeSelf);
            Build(kind, source, anchor);
        }
        internal static void Build(DreamEncounterKind kind, Animator source, Transform anchor)
        {
            if (!source || !source.avatar || !source.runtimeAnimatorController)
                throw new InvalidOperationException("Vanilla dream NPC rig unavailable: " + PrefabName(kind));
            var idle = source.runtimeAnimatorController.animationClips.FirstOrDefault(c => c && c.name == IdleName(kind));
            if (!idle || idle.legacy || !idle.isLooping)
                throw new InvalidOperationException("Audited looping NPC idle unavailable: " + IdleName(kind));

            // Only meshes and bones from the animator subtree. Skeleton weapons are
            // equipped by Humanoid from randomWeapon/randomShield, never part of this
            // subtree. Neither Humanoid nor its equipment factory is instantiated.
            var visual = DreamContentVisual.Project(source.transform, anchor, false);
            var animator = visual.AddComponent<Animator>(); animator.avatar = source.avatar;
            var playback = visual.AddComponent<DreamNpcIdle>(); playback.Initialize(animator, idle);

            // Renderer.localBounds covers all combat animations, not the standing
            // silhouette. Bake the idle pose once before choosing scale and collider.
            var bounds = StandingBounds(visual.transform, anchor);
            float scale = Scale(kind, bounds.size.y); visual.transform.localScale *= scale;
            bounds = new Bounds(bounds.center * scale, bounds.size * scale);
            var offset = new Vector3(-bounds.center.x, .03f - bounds.min.y, -bounds.center.z);
            visual.transform.localPosition += offset; bounds.center += offset;
            playback.Pin();
            var collider = anchor.gameObject.AddComponent<CapsuleCollider>();
            collider.radius = Radius(bounds.size); collider.height = bounds.size.y; collider.center = bounds.center;
        }
        private static Bounds StandingBounds(Transform visual, Transform anchor)
        {
            var mesh = new Mesh(); bool found = false; var bounds = new Bounds();
            try
            {
                foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
                {
                    Bounds local;
                    if (renderer is SkinnedMeshRenderer skin)
                    {
                        // Compensate for the renderer's import scale (Skeleton ~133x,
                        // Troll ~130x): TransformPoint below applies that scale once.
                        skin.BakeMesh(mesh, true); mesh.RecalculateBounds(); local = mesh.bounds;
                    }
                    else if (renderer is MeshRenderer && renderer.GetComponent<MeshFilter>() is MeshFilter filter && filter.sharedMesh)
                        local = filter.sharedMesh.bounds;
                    else continue;
                    for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
                    {
                        var corner = local.center + Vector3.Scale(local.extents, new Vector3(x, y, z));
                        var point = anchor.InverseTransformPoint(renderer.transform.TransformPoint(corner));
                        if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                        else bounds.Encapsulate(point);
                    }
                }
                if (!found) throw new InvalidOperationException("Dream NPC has no projected meshes.");
                Radius(bounds.size); // Reject degenerate/nonfinite bounds before placement.
                return bounds;
            }
            finally { UnityEngine.Object.Destroy(mesh); }
        }
    }
}
