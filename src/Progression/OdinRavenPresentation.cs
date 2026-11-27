using System;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // Private clone only. The native raven controller begins in a hidden
    // state until its appearance trigger is fired. Guard the selected body
    // after animation evaluation, without enabling tutorial icons or FX.
    internal sealed class OdinRavenPresentation : MonoBehaviour
    {
        private Renderer[] bodies = Array.Empty<Renderer>();
        private Animator[] animators = Array.Empty<Animator>();
        private bool[] introduced = Array.Empty<bool>();
        private bool reportedRepair, reportedAnchor, frozen;
        private Transform[] rig = Array.Empty<Transform>();
        private Vector3[] positions = Array.Empty<Vector3>(), scales = Array.Empty<Vector3>();
        private Quaternion[] rotations = Array.Empty<Quaternion>();
        private Transform[] anchors = Array.Empty<Transform>();
        private Vector3[] anchorPositions = Array.Empty<Vector3>();
        private Vector3 bodyCenter;
        private bool captured;
        private int badFrames;

        // Capture the working local rig pose AFTER the actor has been placed
        // at its destination, before the next Animator evaluation.
        internal void CaptureAnchor()
        {
            rig = GetComponentsInChildren<Transform>(true).Where(t => t != transform).ToArray();
            positions = rig.Select(t => t.localPosition).ToArray();
            rotations = rig.Select(t => t.localRotation).ToArray();
            scales = rig.Select(t => t.localScale).ToArray();
            anchors = bodies.Where(b => b).SelectMany(b =>
                b is SkinnedMeshRenderer skin && skin.rootBone && skin.rootBone.IsChildOf(transform)
                    ? new[] { b.transform, skin.rootBone } : new[] { b.transform })
                .Where(t => t != transform).Distinct()
                .OrderBy(t => Depth(t)).ToArray();
            anchorPositions = anchors.Select(t => transform.InverseTransformPoint(t.position)).ToArray();
            var body = Body;
            if (body) bodyCenter = transform.InverseTransformPoint(body.bounds.center);
            captured = body;
        }

        private int Depth(Transform t)
        {
            int depth = 0;
            for (; t && t != transform; t = t.parent) depth++;
            return depth;
        }

        private void RestoreRig()
        {
            foreach (var animator in animators)
                if (animator) animator.enabled = false;
            for (int i = 0; i < rig.Length; i++)
            {
                if (!rig[i]) continue;
                rig[i].localPosition = positions[i];
                rig[i].localRotation = rotations[i];
                rig[i].localScale = scales[i];
            }
            frozen = true;
            Debug.LogWarning("[AwakeningPath] Raven animation displaced the rig repeatedly; restored stationary native pose.");
        }

        private void KeepBodyAtActor()
        {
            if (!captured || frozen) return;
            bool corrected = false;
            // Do not suppress small native idle motions. Correct only a gross
            // translation of the renderer or skeleton relative to the actor.
            for (int i = 0; i < anchors.Length; i++)
            {
                var t = anchors[i];
                if (!t) continue;
                var expected = transform.TransformPoint(anchorPositions[i]);
                if ((t.position - expected).sqrMagnitude <= 4f) continue;
                t.position = expected;
                corrected = true;
            }
            var body = Body;
            if (!body) return;
            var expectedCenter = transform.TransformPoint(bodyCenter);
            var delta = expectedCenter - body.bounds.center;
            // Bounds can lag skeletal updates. If they remain displaced for
            // multiple frames, restore the actual pre-animation local pose.
            if (delta.sqrMagnitude > 9f) badFrames++;
            else badFrames = 0;
            if (corrected && !reportedAnchor)
            {
                reportedAnchor = true;
                Debug.Log("[AwakeningPath] Corrected native raven rig displacement.");
            }
            if (badFrames >= 3) RestoreRig();
        }
        internal void Initialize(Renderer[] selected)
        {
            bodies = selected;
            animators = GetComponentsInChildren<Animator>(true)
                .Where(a => a && a.runtimeAnimatorController
                    && bodies.Any(b => b && (b.transform == a.transform || b.transform.IsChildOf(a.transform))))
                .ToArray();
            introduced = new bool[animators.Length];
        }

        internal Renderer Body => bodies.FirstOrDefault(b => b && b.gameObject.activeInHierarchy)
            ?? bodies.FirstOrDefault(b => b);

        private void Update()
        {
            if (frozen) return;
            for (int i = 0; i < animators.Length; i++)
            {
                var animator = animators[i];
                if (introduced[i] || !animator || !animator.isActiveAndEnabled || !animator.isInitialized) continue;
                introduced[i] = true;
                var parameters = animator.parameters;
                var appearance = parameters.FirstOrDefault(p =>
                    p.type == AnimatorControllerParameterType.Trigger && p.name == "teleportin");
                if (appearance != null)
                {
                    animator.SetTrigger(appearance.nameHash);
                    Debug.Log("[AwakeningPath] Native raven appearance trigger: teleportin");
                }
                else Debug.LogWarning("[AwakeningPath] Native raven has no teleportin trigger; parameters="
                    + string.Join(", ", parameters.Select(p => p.name + ":" + p.type)));
            }
        }

        private void LateUpdate()
        {
            // Animation curves can deactivate a nested mesh even when the
            // renderer itself is enabled. Repair only the selected body paths.
            foreach (var renderer in bodies)
            {
                if (!renderer) continue;
                if (!renderer.gameObject.activeInHierarchy || !renderer.enabled || renderer.forceRenderingOff)
                {
                    if (!reportedRepair)
                    {
                        reportedRepair = true;
                        Debug.Log("[AwakeningPath] Restoring private raven body after animation: " + renderer.name);
                    }
                    for (var t = renderer.transform; t && t != transform; t = t.parent)
                        if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                    renderer.enabled = true;
                    renderer.forceRenderingOff = false;
                }
            }
            KeepBodyAtActor();
        }
    }
}
