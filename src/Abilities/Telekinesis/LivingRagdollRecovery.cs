using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Cosmetic get-up. Keep the native Animator untouched except for culling;
    // align the temporary visible skeleton before swapping renderers.
    internal sealed class LivingRagdollRecovery
    {
        internal sealed class Rig
        {
            internal readonly List<ReferenceBone> Bones = new List<ReferenceBone>();
        }
        internal sealed class ReferenceBone
        {
            internal Transform Proxy, Live;
            internal Vector3 RootPosition, LiveOffset;
            internal Quaternion RootRotation, LiveRotation;
            internal int FrameIndex = -1;
        }
        private sealed class Bone
        {
            internal ReferenceBone Reference;
            internal Vector3 StartPosition, FinalPosition;
            internal Quaternion StartRotation, FinalRotation;
        }
        private readonly List<Bone> bones = new List<Bone>();
        private readonly List<KeyValuePair<Animator, AnimatorCullingMode>> animators =
            new List<KeyValuePair<Animator, AnimatorCullingMode>>();
        private readonly Transform root;
        private readonly float started;
        private readonly bool hasFinal;
        internal int MappedCount { get; private set; }
        internal int BoneCount => bones.Count;

        private LivingRagdollRecovery(Transform root, bool hasFinal)
        { this.root = root; this.hasFinal = hasFinal; started = Time.realtimeSinceStartup; }

        private sealed class NameIndex
        {
            private readonly Dictionary<string, Transform> exact = new Dictionary<string, Transform>(StringComparer.Ordinal);
            private readonly Dictionary<string, Transform> normalized = new Dictionary<string, Transform>(StringComparer.Ordinal);
            private static void AddUnique(Dictionary<string, Transform> map, string name, Transform bone)
            {
                if (string.IsNullOrEmpty(name)) return;
                if (map.TryGetValue(name, out var previous))
                { if (previous != bone) map[name] = null; }
                else map.Add(name, bone);
            }
            internal void Add(Transform bone)
            {
                if (!bone) return;
                AddUnique(exact, bone.name, bone);
                AddUnique(normalized, Normalize(bone.name), bone);
            }
            internal Transform Find(string name)
            {
                if (exact.TryGetValue(name, out var match) && match) return match;
                return normalized.TryGetValue(Normalize(name), out match) ? match : null;
            }
        }
        private static string Normalize(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var separator = name.LastIndexOf(':');
            if (separator >= 0) name = name.Substring(separator + 1);
            var result = new StringBuilder(name.Length);
            foreach (var c in name)
                if (char.IsLetterOrDigit(c)) result.Append(char.ToLowerInvariant(c));
            return result.ToString();
        }

        // Capture at creation, not after the limbs have fallen. The reference
        // pose guarantees a timed blend even if the native rig uses completely
        // different names for its physics bodies and animated bones.
        internal static Rig CaptureRig(Character target, GameObject puppet, Rigidbody[] limbs)
        {
            if (!target || !puppet || limbs == null) return null;
            var rig = new Rig();
            var root = target.transform;
            var proxySkin = puppet.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var liveSkin = target.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var skinBones = new HashSet<Transform>();
            var transforms = new HashSet<Transform>();
            var liveNames = new NameIndex();
            var allLiveNames = new NameIndex();
            foreach (var renderer in liveSkin)
                foreach (var bone in renderer.bones) liveNames.Add(bone);
            foreach (var bone in target.GetComponentsInChildren<Transform>(true))
                if (bone != root) allLiveNames.Add(bone);
            foreach (var renderer in proxySkin)
                foreach (var bone in renderer.bones)
                    if (bone && bone.IsChildOf(puppet.transform))
                    { skinBones.Add(bone); transforms.Add(bone); }
            foreach (var limb in limbs)
                if (limb) transforms.Add(limb.transform);

            var direct = new Dictionary<Transform, Transform>();
            // The very same shared mesh has the same skin-bind indices. This
            // also works when the corpse's transform names have been changed.
            foreach (var renderer in proxySkin)
            {
                if (!renderer.sharedMesh) continue;
                SkinnedMeshRenderer match = null;
                foreach (var other in liveSkin)
                    if (other.sharedMesh == renderer.sharedMesh && other.bones.Length == renderer.bones.Length)
                    {
                        if (match) { match = null; break; }
                        match = other;
                    }
                if (!match) continue;
                var source = renderer.bones; var destination = match.bones;
                for (var n = 0; n < source.Length; n++)
                    if (source[n] && destination[n] && destination[n] != root && transforms.Contains(source[n]))
                        direct[source[n]] = destination[n];
            }
            foreach (var bone in transforms)
            {
                if (direct.ContainsKey(bone)) continue;
                var match = liveNames.Find(bone.name);
                if (!match) match = allLiveNames.Find(bone.name);
                if (match && match != root) direct[bone] = match;
            }

            foreach (var proxy in transforms)
            {
                var reference = new ReferenceBone {
                    Proxy = proxy,
                    RootPosition = root.InverseTransformPoint(proxy.position),
                    RootRotation = Quaternion.Inverse(root.rotation) * proxy.rotation
                };
                // Prefer a real skin-bone match. Unmatched collider/bone
                // transforms may follow their closest mapped ancestor with
                // offsets measured in the ORIGINAL reference pose, not prone pose.
                var ancestor = proxy;
                while (ancestor && !direct.ContainsKey(ancestor)) ancestor = ancestor.parent;
                if (ancestor)
                {
                    reference.Live = direct[ancestor];
                    reference.LiveOffset = ancestor.InverseTransformPoint(proxy.position);
                    reference.LiveRotation = Quaternion.Inverse(ancestor.rotation) * proxy.rotation;
                }
                // Identify the closest physical body for bridging observer
                // snapshots, including skin bones that are not rigidbodies.
                var current = proxy;
                while (current && reference.FrameIndex < 0)
                {
                    for (var n = 0; n < limbs.Length; n++)
                        if (limbs[n] && limbs[n].transform == current) { reference.FrameIndex = n; break; }
                    current = current.parent;
                }
                rig.Bones.Add(reference);
            }
            rig.Bones.Sort((a,b) => Depth(a.Proxy).CompareTo(Depth(b.Proxy)));
            return rig.Bones.Count >= 3 ? rig : null;
        }

        internal static bool TryCreate(Character target, GameObject puppet, Rigidbody[] limbs,
            Rig rig, LivingRagdollFrame finalFrame, out LivingRagdollRecovery result)
        {
            result = null;
            if (!target || !puppet || limbs == null || limbs.Length < 3 || rig == null || rig.Bones.Count < 3)
                return false;
            var candidate = new LivingRagdollRecovery(target.transform, finalFrame != null);
            foreach (var reference in rig.Bones)
            {
                var proxy = reference.Proxy;
                if (!proxy) continue;
                var position = proxy.position; var rotation = proxy.rotation;
                var finalPosition = position; var finalRotation = rotation;
                var n = reference.FrameIndex;
                if (finalFrame != null && n >= 0 && n < finalFrame.Positions.Length && limbs[n])
                {
                    // Carry the current skin-bone offset through the final
                    // authoritative rigidbody snapshot without a pose snap.
                    var limb = limbs[n].transform;
                    var delta = finalFrame.Rotations[n] * Quaternion.Inverse(limb.rotation);
                    finalPosition = finalFrame.Root + finalFrame.Positions[n] + delta * (position - limb.position);
                    finalRotation = delta * rotation;
                }
                candidate.bones.Add(new Bone {
                    Reference = reference,
                    StartPosition = target.transform.InverseTransformPoint(position),
                    StartRotation = Quaternion.Inverse(target.transform.rotation) * rotation,
                    FinalPosition = target.transform.InverseTransformPoint(finalPosition),
                    FinalRotation = Quaternion.Inverse(target.transform.rotation) * finalRotation
                });
                if (reference.Live) candidate.MappedCount++;
            }
            if (candidate.bones.Count < 3) return false;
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
                    if (!limb) continue;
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
            var bridge = hasFinal ? Mathf.Clamp01(elapsed / .08f) : 1f;
            var weight = LivingRagdollRules.RecoveryWeight(elapsed);
            foreach (var bone in bones)
            {
                var reference = bone.Reference;
                if (!reference.Proxy) continue;
                var start = root.TransformPoint(Vector3.Lerp(bone.StartPosition, bone.FinalPosition, bridge));
                var rotation = root.rotation * Quaternion.Slerp(bone.StartRotation, bone.FinalRotation, bridge);
                var end = reference.Live ? reference.Live.TransformPoint(reference.LiveOffset) : root.TransformPoint(reference.RootPosition);
                var endRotation = reference.Live ? reference.Live.rotation * reference.LiveRotation : root.rotation * reference.RootRotation;
                reference.Proxy.SetPositionAndRotation(Vector3.Lerp(start, end, weight),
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
