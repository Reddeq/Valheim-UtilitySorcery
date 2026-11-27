using System;
using System.Linq;
using System.Collections.Generic;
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
        private Vector3 landingSurface;
        private Mesh contactMesh;
        private readonly List<Vector3> contactVertices=new List<Vector3>();
        private readonly float[] contactSamples=new float[3];
        private int contactCount, contactAttempts;
        private float contactAge, nextContact=.55f, targetRootY;
        private bool grounded, contactFinished;
        internal const float ContactClearance=.012f, MaxGroundCorrection=.85f;

        // Both normal terrain landings and the ceremonial stone perch supply
        // a real collider hit. Adjust the private model pivot, not the route.
        internal static float GroundCorrection(float surfaceY,float footY)
        {
            float delta=surfaceY+ContactClearance-footY;
            if(float.IsNaN(delta) || float.IsInfinity(delta) || Mathf.Abs(delta)>MaxGroundCorrection) return 0f;
            return Mathf.Abs(delta)<.008f?0f:delta;
        }

        // Capture the working local rig pose AFTER the actor has been placed
        // at its destination, before the next Animator evaluation.
        internal void CaptureAnchor(Vector3 surface)
        {
            landingSurface=surface;
            targetRootY=transform.position.y;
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

        // Skinned renderer bounds are authored for animation culling and
        // often extend below the claws. Measure the actual current mesh.
        private bool TryContactHeight(out float footY)
        {
            footY=float.PositiveInfinity;
            bool found=false;
            foreach(var renderer in bodies)
            {
                if(!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                try
                {
                    Matrix4x4 matrix=renderer.localToWorldMatrix;
                    if(renderer is SkinnedMeshRenderer skin && skin.sharedMesh)
                    {
                        if(!contactMesh) contactMesh=new Mesh { name="Private Hugin contact probe" };
                        skin.BakeMesh(contactMesh,false);
                        contactMesh.GetVertices(contactVertices);
                    }
                    else if(renderer is MeshRenderer && renderer.GetComponent<MeshFilter>() is MeshFilter filter && filter.sharedMesh)
                        filter.sharedMesh.GetVertices(contactVertices);
                    else continue;
                    if(contactVertices.Count==0) continue;
                    float low=float.PositiveInfinity, high=float.NegativeInfinity;
                    float minX=float.PositiveInfinity,maxX=float.NegativeInfinity;
                    float minZ=float.PositiveInfinity,maxZ=float.NegativeInfinity;
                    foreach(var vertex in contactVertices)
                    {
                        var world=matrix.MultiplyPoint3x4(vertex);
                        low=Mathf.Min(low,world.y); high=Mathf.Max(high,world.y);
                        minX=Mathf.Min(minX,world.x); maxX=Mathf.Max(maxX,world.x);
                        minZ=Mathf.Min(minZ,world.z); maxZ=Mathf.Max(maxZ,world.z);
                    }
                    // A hidden or displaced animation pose must not drag the
                    // bird underground; wait for another settled sample.
                    float width=Mathf.Max(maxX-minX,maxZ-minZ);
                    float height=high-low;
                    if(float.IsNaN(low) || float.IsInfinity(low) || height<.025f
                        || height>2.5f || width>3f
                        || Mathf.Abs((minX+maxX)*.5f-landingSurface.x)>1.5f
                        || Mathf.Abs((minZ+maxZ)*.5f-landingSurface.z)>1.5f
                        || Mathf.Abs(low-landingSurface.y)>MaxGroundCorrection) continue;
                    footY=Mathf.Min(footY,low);
                    found=true;
                }
                catch(Exception)
                {
                    // Optional local presentation; never invalidate the guide.
                    // Another selected body/settled pose can supply contact.
                }
            }
            return found;
        }

        private void UpdateGroundContact()
        {
            if(!captured) return;
            contactAge+=Mathf.Min(Time.deltaTime,.1f);
            // Give the native teleport-in animation time to place its rig.
            // Sample only a few times per landing, not a mesh bake every frame.
            if(!contactFinished && contactAge>=nextContact)
            {
                nextContact=contactAge+.16f;
                contactAttempts++;
                if(TryContactHeight(out var foot))
                {
                    float correction=GroundCorrection(landingSurface.y,foot);
                    contactSamples[contactCount++]=transform.position.y+correction;
                    if(contactCount==contactSamples.Length)
                    {
                        Array.Sort(contactSamples);
                        targetRootY=contactSamples[1];
                        grounded=true; contactFinished=true;
                        Debug.Log("[AwakeningPath] Raven ground contact: surface="+landingSurface.y.ToString("F3")
                            +"; feet="+foot.ToString("F3")+"; correction="+(targetRootY-transform.position.y).ToString("F3"));
                    }
                }
                if(contactAttempts>=10 && !contactFinished)
                {
                    contactFinished=true;
                    Debug.LogWarning("[AwakeningPath] Raven ground contact could not be measured; retaining native placement.");
                }
            }
            if(grounded)
            {
                var point=transform.position;
                point.y=Mathf.MoveTowards(point.y,targetRootY,1.2f*Mathf.Min(Time.deltaTime,.1f));
                transform.position=point;
            }
        }

        private void OnDestroy()
        {
            if(contactMesh) Destroy(contactMesh);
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
            UpdateGroundContact();
        }
    }
}
