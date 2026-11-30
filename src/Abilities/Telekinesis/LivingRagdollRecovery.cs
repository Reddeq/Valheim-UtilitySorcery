using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Cosmetic get-up. The living skeleton stays under its native Animator.
    // Instead of overriding animated bones, align the temporary corpse rig to
    // them and swap renderers only when the two poses coincide.
    internal sealed class LivingRagdollRecovery
    {
        private sealed class Bone
        {
            internal Transform Proxy, Live;
            internal Vector3 StartPosition, FinalPosition;
            internal Quaternion StartRotation, FinalRotation;
            internal Vector3 LocalOffset;
            internal Quaternion LocalRotation;
        }
        private readonly List<Bone> bones = new List<Bone>();
        private readonly List<KeyValuePair<Animator, AnimatorCullingMode>> animators =
            new List<KeyValuePair<Animator, AnimatorCullingMode>>();
        private readonly Transform root;
        private readonly float started;
        private readonly bool hasFinal;
        internal int MappedCount { get; private set; }

        private LivingRagdollRecovery(Transform root, bool hasFinal)
        { this.root = root; this.hasFinal = hasFinal; started = Time.realtimeSinceStartup; }

        internal static bool TryCreate(Character target, GameObject puppet, Rigidbody[] limbs, Rigidbody anchor,
            LivingRagdollFrame finalFrame, out LivingRagdollRecovery result)
        {
            result = null;
            if (!target || !puppet || !anchor || limbs == null || limbs.Length < 3) return false;
            var candidate = new LivingRagdollRecovery(target.transform, finalFrame != null);
            // Restrict matches to skinned mesh bones, which avoids duplicate
            // names from effects/equipment elsewhere on the character.
            var live = new Dictionary<string, Transform>(StringComparer.Ordinal);
            var duplicates = new HashSet<string>(StringComparer.Ordinal);
            foreach (var renderer in target.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (var bone in renderer.bones)
                    if (bone)
                    {
                        if (live.TryGetValue(bone.name, out var old) && old != bone) duplicates.Add(bone.name);
                        else live[bone.name] = bone;
                    }
            // Some native meshes reference only a subset of the skeleton.
            foreach (var bone in target.GetComponentsInChildren<Transform>(true))
                if (bone && !live.ContainsKey(bone.name)) live.Add(bone.name, bone);
            var direct = new Dictionary<Transform, Transform>();
            foreach (var limb in limbs)
                if (limb && !duplicates.Contains(limb.name) && live.TryGetValue(limb.name, out var match)
                    && match && match != target.transform) direct[limb.transform] = match;
            if (!direct.ContainsKey(anchor.transform) || direct.Count < 3 || direct.Count * 4 < limbs.Length * 3)
                return false;
            candidate.MappedCount = direct.Count;
            for (var index = 0; index < limbs.Length; index++)
            {
                var limb = limbs[index];
                if (!limb) return false;
                var proxy = limb.transform;
                var position = proxy.position;
                var rotation = proxy.rotation;
                var finalPosition = finalFrame == null ? position : finalFrame.Root + finalFrame.Positions[index];
                var finalRotation = finalFrame == null ? rotation : finalFrame.Rotations[index];
                var reference = proxy;
                while (reference && !direct.ContainsKey(reference)) reference = reference.parent;
                if (!reference) reference = anchor.transform;
                var bone = new Bone {
                    Proxy = proxy, Live = direct[reference],
                    StartPosition = target.transform.InverseTransformPoint(position),
                    StartRotation = Quaternion.Inverse(target.transform.rotation) * rotation,
                    FinalPosition = target.transform.InverseTransformPoint(finalPosition),
                    FinalRotation = Quaternion.Inverse(target.transform.rotation) * finalRotation,
                    LocalOffset = reference.InverseTransformPoint(position),
                    LocalRotation = Quaternion.Inverse(reference.rotation) * rotation
                };
                if (reference == proxy) { bone.LocalOffset = Vector3.zero; bone.LocalRotation = Quaternion.identity; }
                candidate.bones.Add(bone);
            }
            // Parent-before-child writes keep nested rigidbody transforms from
            // accidentally moving a child after its pose has been applied.
            candidate.bones.Sort((a,b) => Depth(a.Proxy).CompareTo(Depth(b.Proxy)));
            try
            {
                foreach (var animator in target.GetComponentsInChildren<Animator>(true))
                    if (animator)
                    {
                        candidate.animators.Add(new KeyValuePair<Animator, AnimatorCullingMode>(animator, animator.cullingMode));
                        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    }
                foreach (var collider in puppet.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var limb in limbs)
                {
                    if (!limb.isKinematic)
                    { limb.linearVelocity = Vector3.zero; limb.angularVelocity = Vector3.zero; }
                    limb.isKinematic = true; limb.detectCollisions = false; limb.useGravity = false;
                }
                result = candidate;
                return true;
            }
            catch { candidate.RestoreAnimator(); throw; }
        }

        private static int Depth(Transform bone)
        {
            var depth = 0;
            while (bone) { depth++; bone = bone.parent; }
            return depth;
        }

        internal bool UpdatePose()
        {
            if (!root) return true;
            var elapsed = Time.realtimeSinceStartup - started;
            // On observers, bridge the last rendered pose to the final packet
            // over the first 80 ms, without a discontinuity at recovery start.
            var bridge = hasFinal ? Mathf.Clamp01(elapsed / .08f) : 1f;
            var weight = LivingRagdollRules.RecoveryWeight(elapsed);
            foreach (var bone in bones)
            {
                if (!bone.Proxy || !bone.Live) continue;
                var start = root.TransformPoint(Vector3.Lerp(bone.StartPosition, bone.FinalPosition, bridge));
                var rotation = root.rotation * Quaternion.Slerp(bone.StartRotation, bone.FinalRotation, bridge);
                var end = bone.Live.TransformPoint(bone.LocalOffset);
                var endRotation = bone.Live.rotation * bone.LocalRotation;
                bone.Proxy.SetPositionAndRotation(Vector3.Lerp(start, end, weight),
                    Quaternion.Slerp(rotation, endRotation, weight));
            }
            return elapsed >= LivingRagdollRules.RecoveryDuration;
        }

        internal void RestoreAnimator()
        {
            foreach (var entry in animators)
                if (entry.Key) entry.Key.cullingMode = entry.Value;
            animators.Clear();
        }
    }
}
