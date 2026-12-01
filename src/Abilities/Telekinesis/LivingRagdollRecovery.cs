using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Recovery must not retarget independent world-space skin bones between
    // different rigs. Restore the proxy's own authored local hierarchy instead.
    internal sealed class LivingRagdollRecovery
    {
        internal sealed class Rig
        {
            internal Transform ProxyRoot, SoftVisual;
            internal bool PhysicalRoot;
            internal Vector3 RootOffset, SoftCentreLocal;
            internal Quaternion RootRotation;
            internal readonly List<ReferenceBone> Bones = new List<ReferenceBone>();
            internal int BindProceduralPose(Dictionary<Transform, Transform> liveByProxy, bool animatedPositions = false)
            {
                int count = 0;
                foreach (var reference in Bones)
                {
                    if (!reference.Proxy || !reference.Parent || !liveByProxy.TryGetValue(reference.Proxy, out var live)
                        || !liveByProxy.TryGetValue(reference.Parent, out var liveParent)
                        || !live || !liveParent || live.parent != liveParent) continue;
                    if ((live.localScale - reference.Scale).sqrMagnitude > .0001f
                        || !ValidRotation(reference.Proxy.localRotation)) continue;
                    reference.Live = live;
                    reference.LiveParent = liveParent;
                    reference.HasLivePose = true;
                    // If the source disappears, use the actual pre-fall pose
                    // rather than the authored T-pose.
                    reference.PreFallRotation = reference.Proxy.localRotation;
                    reference.HasAnimatedPosition = animatedPositions;
                    reference.PreFallPosition = reference.Proxy.localPosition;
                    count++;
                }
                return count;
            }
        }
        internal sealed class ReferenceBone
        {
            internal Transform Proxy, Parent;
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal Vector3 Scale;
            // Only populated for a procedural copy of the exact same hierarchy.
            internal Transform Live, LiveParent;
            internal bool HasLivePose, HasAnimatedPosition;
            internal Vector3 PreFallPosition;
            internal Quaternion PreFallRotation;
        }
        private sealed class Bone
        {
            internal ReferenceBone Reference;
            internal Vector3 StartPosition, StartScale;
            internal Quaternion StartRotation;
        }
        private readonly List<Bone> bones = new List<Bone>();
        private readonly List<KeyValuePair<Animator, AnimatorCullingMode>> animators =
            new List<KeyValuePair<Animator, AnimatorCullingMode>>();
        private readonly Transform root;
        private readonly Rig rig;
        private readonly Rigidbody[] limbs;
        private readonly Vector3 startRootPosition;
        private readonly Quaternion startRootRotation;
        private readonly float started, maxOffset, duration, animatedPositionLimit;
        private readonly bool serpentine, softBody;
        private readonly Vector3 softCentreOffset, startSoftCentre;
        internal int BoneCount => bones.Count;

        private LivingRagdollRecovery(Transform root, Rig rig, Rigidbody[] limbs, LivingRagdollProfile profile)
        {
            this.root = root; this.rig = rig; this.limbs = limbs;
            maxOffset = profile.MaxOffset; duration = profile.RecoveryDuration;
            serpentine = profile.Procedural?.IsSerpentine == true;
            animatedPositionLimit = serpentine || profile.Procedural?.IsGjall == true
                ? Mathf.Max(4f, profile.Procedural.Extent + 2f) : 4f;
            startRootPosition = rig.ProxyRoot.position;
            startRootRotation = rig.ProxyRoot.rotation;
            softBody = profile.Procedural?.IsSoftBody == true && rig.PhysicalRoot;
            // Use the physical centre of the sphere, rather than the
            // foot-level root, when blending a rolled Blob to upright.
            softCentreOffset = softBody
                ? Vector3.Scale(rig.SoftCentreLocal, rig.ProxyRoot.lossyScale)
                : Vector3.zero;
            startSoftCentre = startRootPosition + startRootRotation * softCentreOffset;
            started = Time.realtimeSinceStartup;
        }

        private static bool ValidRotation(Quaternion q)
        {
            var n = q.x*q.x + q.y*q.y + q.z*q.z + q.w*q.w;
            return TelekinesisBalance.Finite(n) && n > .8f && n < 1.2f;
        }

        // Snapshot the authored proxy itself, before world-space pose matching
        // or physics. This is the only destination skeleton used in recovery.
        internal static Rig CaptureRig(Character target, GameObject puppet, Rigidbody[] limbs)
        {
            if (!target || !puppet || limbs == null || limbs.Length < 1) return null;
            var proxyRoot = puppet.transform;
            var rig = new Rig {
                ProxyRoot = proxyRoot,
                RootOffset = target.transform.InverseTransformPoint(proxyRoot.position),
                RootRotation = Quaternion.Inverse(target.transform.rotation) * proxyRoot.rotation
            };
            foreach (var limb in limbs)
                if (limb && limb.transform == proxyRoot) rig.PhysicalRoot = true;
            foreach (var bone in puppet.GetComponentsInChildren<Transform>(true))
            {
                if (!bone || bone == proxyRoot) continue;
                if (!TelekinesisThrowMath.Finite(bone.localPosition) || !ValidRotation(bone.localRotation)
                    || !TelekinesisThrowMath.Finite(bone.localScale)) return null;
                rig.Bones.Add(new ReferenceBone {
                    Proxy = bone, Parent = bone.parent, Position = bone.localPosition,
                    Rotation = bone.localRotation, Scale = bone.localScale
                });
            }
            return rig.Bones.Count >= 3 || limbs.Length == 1 && rig.PhysicalRoot && rig.Bones.Count >= 1 ? rig : null;
        }

        internal static bool TryCreate(Character target, GameObject puppet, Rigidbody[] limbs,
            Rig rig, LivingRagdollProfile profile, out LivingRagdollRecovery result)
        {
            result = null;
            if (!target || !puppet || limbs == null || rig == null || profile == null
                || limbs.Length != profile.LimbCount || limbs.Length < (profile.Procedural?.IsSoftBody == true ? 1 : 3)
                || rig.ProxyRoot != puppet.transform || rig.Bones.Count < (profile.Procedural?.IsWisp == true ? 1 : 3)) return false;
            var candidate = new LivingRagdollRecovery(target.transform, rig, limbs, profile);
            if (!TelekinesisThrowMath.Finite(candidate.startRootPosition)
                || !ValidRotation(candidate.startRootRotation)) return false;
            // Capture the currently displayed pose before disabling the physics
            // interpolator. Never change scale or independently write skin bones
            // in world space.
            foreach (var reference in rig.Bones)
            {
                var bone = reference.Proxy;
                if (!bone || bone.parent != reference.Parent
                    || !TelekinesisThrowMath.Finite(bone.localPosition) || !ValidRotation(bone.localRotation)
                    || (bone == rig.SoftVisual && profile.Procedural?.IsSoftBody == true
                        ? !SoftBodyRagdollPlanner.ValidShape(bone.localScale, reference.Scale)
                        : (bone.localScale - reference.Scale).sqrMagnitude > .0001f)) return false;
                candidate.bones.Add(new Bone {
                    Reference = reference, StartPosition = bone.localPosition,
                    StartRotation = bone.localRotation, StartScale = bone.localScale
                });
            }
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
                    limb.interpolation = RigidbodyInterpolation.None;
                    limb.isKinematic = true; limb.detectCollisions = false; limb.useGravity = false;
                }
                // Physics cannot take back control of the rig once blending
                // starts. Reapply the captured pose after the mode transition.
                candidate.ApplyPose(0f);
                Physics.SyncTransforms();
                result = candidate;
                return true;
            }
            catch { candidate.RestoreAnimator(); throw; }
        }

        private void ApplyPose(float weight)
        {
            var proxyRoot = rig.ProxyRoot;
            var destination = root.TransformPoint(rig.RootOffset);
            // A non-physical container stays in its original orientation. Its
            // descendants may have travelled many metres in physics; rotating
            // that distant parent during the blend creates a huge orbital arc.
            // If the root itself is a physical bone, it must recover rotation.
            var destinationRotation = rig.PhysicalRoot || serpentine
                ? root.rotation * rig.RootRotation : startRootRotation;
            var blendedRotation = Quaternion.Slerp(startRootRotation, destinationRotation, weight);
            var blendedPosition = Vector3.Lerp(startRootPosition, destination, weight);
            if (softBody)
            {
                var destinationCentre = destination + destinationRotation * softCentreOffset;
                blendedPosition = Vector3.Lerp(startSoftCentre, destinationCentre, weight)
                    - blendedRotation * softCentreOffset;
            }
            proxyRoot.SetPositionAndRotation(blendedPosition, blendedRotation);
            foreach (var bone in bones)
            {
                var reference = bone.Reference;
                if (!reference.Proxy || reference.Proxy.parent != reference.Parent)
                    throw new InvalidOperationException("proxy hierarchy changed during recovery");
                var rotation = reference.Rotation;
                var position = reference.HasAnimatedPosition ? reference.PreFallPosition : reference.Position;
                // Same-rig procedural meshes can follow current native animation
                // in LOCAL rotation space. Positions stay in the authored proxy
                // hierarchy; never retarget world coordinates or copy scale.
                if (reference.HasLivePose)
                {
                    rotation = reference.PreFallRotation;
                    if (reference.Live && reference.Live.parent == reference.LiveParent
                        && (reference.Live.localScale - reference.Scale).sqrMagnitude <= .0001f
                        && ValidRotation(reference.Live.localRotation))
                    {
                        rotation = reference.Live.localRotation;
                        if (reference.HasAnimatedPosition && reference.LiveParent
                            && TelekinesisThrowMath.Finite(reference.Live.localPosition)
                            && reference.LiveParent.TransformVector(reference.Live.localPosition - reference.Position).sqrMagnitude
                                <= animatedPositionLimit * animatedPositionLimit)
                            position = reference.Live.localPosition;
                    }
                }
                reference.Proxy.localPosition = Vector3.Lerp(bone.StartPosition, position, weight);
                reference.Proxy.localRotation = Quaternion.Slerp(bone.StartRotation, rotation, weight);
                if (reference.Proxy == rig.SoftVisual)
                    reference.Proxy.localScale = Vector3.Lerp(bone.StartScale, reference.Scale, weight);
            }
            // Bounds are in metres, not local units (some native rigs have
            // centimetre-scale parents). Fail before rendering a runaway mesh.
            foreach (var limb in limbs)
                if (!limb || !TelekinesisThrowMath.Finite(limb.transform.position)
                    || (limb.transform.position - root.position).sqrMagnitude > maxOffset * maxOffset)
                    throw new InvalidOperationException("proxy recovery escaped profile safety bound");
        }

        internal bool UpdatePose()
        {
            if (!root || !rig.ProxyRoot) return true;
            var elapsed = Time.realtimeSinceStartup - started;
            ApplyPose(LivingRagdollRules.RecoveryWeight(elapsed, duration));
            return elapsed >= duration;
        }

        internal void RestoreAnimator()
        {
            foreach (var entry in animators)
                if (entry.Key) entry.Key.cullingMode = entry.Value;
            animators.Clear();
        }
    }
}
