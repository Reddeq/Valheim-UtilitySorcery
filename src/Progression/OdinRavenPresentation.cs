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
        private readonly List<Vector3> worldVertices=new List<Vector3>();
        private Transform[] feet=Array.Empty<Transform>();
        private int contactCount, contactAttempts;
        private float contactAge, nextContact=.55f, initialRootY;
        private bool contactFinished, reportedProbeFailure, stonePerch;
        private Action onLanded;
        private OdinRavenFlightPose flightPose;
        private AudioSource flap;
        private bool flapResolved;
        private float nextFlap;
        private bool flying, flightUnavailable, flightPerch;
        private Vector3 flightFrom, flightTo;
        private Quaternion flightStartRotation, flightDirection, flightEndRotation;
        private float flightHeight, flightDuration, flightAge, flightStartOffset, contactCorrection, idleAge;
        internal bool LandingReady => contactFinished && !flying;
        internal bool Flying => flying;
        internal bool FlightUnavailable => flightUnavailable;

        internal bool CanFlyTo(Vector3 destination,Func<Vector3,Vector3,bool> clear)
            => LandingReady && OdinRavenFlight.TryArc(landingSurface,destination,clear,out _);

        internal bool TryFly(Vector3 destination,Quaternion facing,bool perch,
            Func<Vector3,Vector3,bool> clear, Action landed)
        {
            if (!LandingReady || flightUnavailable ||
                !OdinRavenFlight.TryArc(landingSurface,destination,clear,out var lift)) return false;
            if (flightPose==null)
            {
                try { flightPose=OdinRavenFlightPose.Create(transform,animators); }
                catch(Exception error)
                { Debug.LogWarning("[AwakeningPath] Hugin flight pose unavailable: "+error.Message); }
                if (flightPose==null)
                {
                    flightUnavailable=true;
                    Debug.LogWarning("[AwakeningPath] No usable Hugin flight cycle; retaining private appearance fallback.");
                    return false;
                }
            }

            flightFrom=landingSurface; flightTo=destination;
            flightStartOffset=transform.position.y-flightFrom.y;
            contactCorrection=0f;
            flightStartRotation=transform.rotation; flightEndRotation=facing;
            var direction=destination-flightFrom; direction.y=0f;
            flightDirection=(direction.sqrMagnitude>.0001f?Quaternion.LookRotation(direction):facing)
                * Quaternion.Euler(0f,flightPose.HeadingOffset,0f);
            flightHeight=lift; flightDuration=OdinRavenFlight.Duration(Vector3.Distance(flightFrom,flightTo));
            flightAge=-RavenFlightMotion.PushOff; flightPerch=perch; onLanded=landed;
            flightPose.Begin(); flying=true;
            if (!flapResolved)
            {
                flapResolved=true;
                try { flap=OdinRavenCall.CreateFlap(gameObject); }
                catch(Exception error) { Debug.LogWarning("[AwakeningPath] Optional Hugin wing audio unavailable: "+error.Message); }
            }
            nextFlap=0f;
            return true;
        }

        private void UpdateFlight()
        {
            if (flightPose==null) return;
            float dt=Mathf.Min(Time.deltaTime,.1f);
            if(!flying)
            {
                idleAge+=dt;
                flightPose.Rest(idleAge);
                return;
            }
            if(dt<=0f) return;
            bool touchingDown=flightAge<flightDuration && flightAge+dt>=flightDuration;
            flightAge+=dt;
            float t=Mathf.Clamp01(flightAge/flightDuration);
            var point=OdinRavenFlight.Position(flightFrom,flightTo,t,flightHeight);
            point.y+=flightStartOffset;
            float turnTime=Mathf.Min(.6f,flightDuration*.44f);
            var rotation=Quaternion.Slerp(flightStartRotation,flightDirection,OdinRavenFlight.Ease(flightAge/turnTime));
            rotation=Quaternion.Slerp(flightEndRotation,rotation,OdinRavenFlight.Ease((flightDuration-flightAge)/turnTime));
            if(touchingDown)
            {
                // Probe once in the exact final pose, then absorb any slope/perch
                // correction during the fold instead of snapping on the last frame.
                landingSurface=flightTo;
                transform.SetPositionAndRotation(point,rotation);
                flightPose.Rest(0f);
                if(TryContactHeight(out var correction)) contactCorrection=correction;
            }
            point.y+=contactCorrection*OdinRavenFlight.Ease((flightAge-flightDuration)/RavenFlightMotion.Fold);
            var velocity=(point-transform.position)/dt;
            float yawRate=Mathf.DeltaAngle(transform.eulerAngles.y,rotation.eulerAngles.y)/dt;
            transform.SetPositionAndRotation(point,rotation);
            float clearance=OdinRavenFlight.Lift(t,flightHeight);
            bool stroke=flightPose.Drive(dt,velocity,yawRate,OdinRavenFlight.Coast(flightAge,flightDuration),
                flightDuration-flightAge,clearance);
            if(stroke && flightAge>=nextFlap)
            { OdinRavenCall.Play(flap,.45f); nextFlap=flightAge+.48f; }
            if(flightAge<flightDuration+RavenFlightMotion.Fold) return;
            flying=false; idleAge=0f; stonePerch=flightPerch;
            flightPose.Rest(0f);
            Debug.Log("[AwakeningPath] Hugin flight landed at "+landingSurface);
            var callback=onLanded; onLanded=null;
            try { callback?.Invoke(); }
            catch(Exception error) { Debug.LogWarning("[AwakeningPath] Raven landing presentation: "+error.Message); }
        }
        // Last-resort offsets measured in the runtime log. Prefer actual
        // local geometry, particularly on uneven ground.
        internal static float FallbackLandingOffset(bool perch) => perch?-.347f:-.71f;
        internal static float LandingRootY(float initial,float measuredOffset)
            => initial+Mathf.Clamp(measuredOffset,-MaxGroundCorrection,MaxGroundCorrection);
        internal void WhenLanded(Action callback)
        {
            if(contactFinished) callback?.Invoke();
            else onLanded+=callback;
        }
        private int surfaceMask;
        internal const float ContactClearance=.005f, MaxGroundCorrection=1.5f;
        internal static bool IsFootBone(string name)
        {
            if(string.IsNullOrEmpty(name)) return false;
            string n=name.ToLowerInvariant();
            return n.Contains("toe") || n.Contains("claw") || n.Contains("talon")
                || n.Contains("foot") || n.Contains("feet") || n.Contains("ankle");
        }
        internal static bool ValidContactBounds(float width,float height,float horizontalOffset,float verticalOffset)
            => width>.005f && width<=8f && height>.005f && height<=6f
                && horizontalOffset<=3f && Mathf.Abs(verticalOffset)<=MaxGroundCorrection;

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
        internal void CaptureAnchor(Vector3 surface,bool perch)
        {
            landingSurface=surface; stonePerch=perch;
            initialRootY=transform.position.y;
            surfaceMask=LayerMask.GetMask("terrain","static_solid");
            rig = GetComponentsInChildren<Transform>(true).Where(t => t != transform).ToArray();
            feet=bodies.OfType<SkinnedMeshRenderer>().Where(b=>b)
                .SelectMany(b=>b.bones).Where(b=>b && b.IsChildOf(transform) && IsFootBone(b.name))
                .Distinct().ToArray();
            Debug.Log("[AwakeningPath] Raven contact bones: "+
                (feet.Length==0?"none; using mesh":string.Join(", ",feet.Select(b=>b.name))));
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
            // Create calls this before the first rendered frame. Evaluate the
            // native pose without displaying an ungrounded model.
            foreach(var renderer in bodies) if(renderer) renderer.forceRenderingOff=true;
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
            if (frozen || flightPose!=null) return;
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

        // CPU skinning in world coordinates avoids the renderer/root-bone
        // scale ambiguity of BakeMesh. Use it when the imported mesh is readable.
        private bool TrySkinVertices(SkinnedMeshRenderer skin)
        {
            var mesh=skin.sharedMesh;
            if(!mesh || !mesh.isReadable) return false;
            var weights=mesh.boneWeights;
            var bind=mesh.bindposes;
            var bones=skin.bones;
            mesh.GetVertices(contactVertices);
            if(weights.Length!=contactVertices.Count || bind.Length!=bones.Length || bones.Length==0) return false;
            var matrices=new Matrix4x4[bones.Length];
            for(int i=0;i<bones.Length;i++)
                matrices[i]=bones[i]?bones[i].localToWorldMatrix*bind[i]:skin.transform.localToWorldMatrix;
            worldVertices.Clear();
            for(int i=0;i<contactVertices.Count;i++)
            {
                var w=weights[i]; var v=contactVertices[i];
                if(w.boneIndex0<0 || w.boneIndex0>=matrices.Length
                    || w.boneIndex1<0 || w.boneIndex1>=matrices.Length
                    || w.boneIndex2<0 || w.boneIndex2>=matrices.Length
                    || w.boneIndex3<0 || w.boneIndex3>=matrices.Length) return false;
                float sum=w.weight0+w.weight1+w.weight2+w.weight3;
                worldVertices.Add(sum>.001f
                    ? (matrices[w.boneIndex0].MultiplyPoint3x4(v)*w.weight0
                        +matrices[w.boneIndex1].MultiplyPoint3x4(v)*w.weight1
                        +matrices[w.boneIndex2].MultiplyPoint3x4(v)*w.weight2
                        +matrices[w.boneIndex3].MultiplyPoint3x4(v)*w.weight3)/sum
                    : skin.transform.TransformPoint(v));
            }
            return worldVertices.Count>0;
        }

        private bool TrySurface(Vector3 point,out float y)
        {
            y=landingSurface.y;
            // Keep the original perch: never accidentally snap a bird on a
            // standing stone down to the terrain several metres below it.
            if(Physics.Raycast(new Vector3(point.x,landingSurface.y+1.25f,point.z),
                Vector3.down,out var hit,2.1f,surfaceMask,QueryTriggerInteraction.Ignore)
                && Mathf.Abs(hit.point.y-landingSurface.y)<.8f)
            { y=hit.point.y; return true; }
            return false;
        }

        private bool TryVertexContact(out float correction,out string detail)
        {
            correction=0f; detail="empty mesh";
            if(worldVertices.Count==0) return false;
            var min=new Vector3(float.PositiveInfinity,float.PositiveInfinity,float.PositiveInfinity);
            var max=new Vector3(float.NegativeInfinity,float.NegativeInfinity,float.NegativeInfinity);
            foreach(var v in worldVertices)
            {
                if(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z)
                    || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z))
                { detail="non-finite vertex"; return false; }
                min=Vector3.Min(min,v); max=Vector3.Max(max,v);
            }
            var size=max-min;
            var center=(min+max)*.5f;
            float dx=center.x-landingSurface.x,dz=center.z-landingSurface.z;
            detail="bounds="+size.ToString("F3")+"; low="+min.y.ToString("F3")+
                "; surface="+landingSurface.y.ToString("F3");
            if(!ValidContactBounds(Mathf.Max(size.x,size.z),size.y,Mathf.Sqrt(dx*dx+dz*dz),
                min.y-landingSurface.y)) return false;
            // The mesh's lowest vertices are a better contact reference than
            // animation culling bounds. Prefer vertices near toe/foot bones,
            // but retain the lowest actual geometry as a generic fallback.
            float lowest=float.PositiveInfinity, nearestFoot=float.PositiveInfinity;
            bool hasFoot=false;
            foreach(var v in worldVertices)
            {
                if(v.y>min.y+Mathf.Max(.12f,size.y*.18f)) continue;
                float surface=landingSurface.y;
                TrySurface(v,out surface);
                float gap=v.y-surface;
                lowest=Mathf.Min(lowest,gap);
                foreach(var foot in feet)
                {
                    if(!foot) continue;
                    var d=v-foot.position;
                    if(d.x*d.x+d.z*d.z>.18f*.18f || Mathf.Abs(d.y)>.35f) continue;
                    nearestFoot=Mathf.Min(nearestFoot,gap); hasFoot=true; break;
                }
            }
            float contact=hasFoot?nearestFoot:lowest;
            if(float.IsInfinity(contact) || float.IsNaN(contact) || Mathf.Abs(contact)>MaxGroundCorrection) return false;
            correction=GroundCorrection(0f,contact);
            detail+="; gap="+contact.ToString("F3")+"; toeVertices="+hasFoot;
            return true;
        }

        private void TransformVertices(Matrix4x4 matrix)
        {
            worldVertices.Clear();
            foreach(var v in contactVertices) worldVertices.Add(matrix.MultiplyPoint3x4(v));
        }

        private bool TryContactHeight(out float correction)
        {
            correction=float.NegativeInfinity;
            bool found=false; string diagnostic="no usable renderer";
            foreach(var renderer in bodies)
            {
                if(!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                try
                {
                    float candidate; string detail;
                    if(renderer is SkinnedMeshRenderer skin && skin.sharedMesh)
                    {
                        bool direct=false;
                        try { direct=TrySkinVertices(skin); }
                        catch(Exception error) { diagnostic="CPU skinning: "+error.Message; }
                        if(direct && TryVertexContact(out candidate,out detail))
                        { correction=Mathf.Max(correction,candidate); found=true; continue; }

                        if(!contactMesh) contactMesh=new Mesh { name="Private Hugin contact probe" };
                        // Unity documents the bake as relative to the renderer
                        // Transform. Explicitly apply that transform exactly once.
                        skin.BakeMesh(contactMesh,false);
                        contactMesh.GetVertices(contactVertices);
                        TransformVertices(skin.transform.localToWorldMatrix);
                        if(TryVertexContact(out candidate,out detail))
                        { correction=Mathf.Max(correction,candidate); found=true; continue; }
                        diagnostic="unscaled bake: "+detail;
                        // Scale-inclusive fallback for imported scaled rigs.
                        skin.BakeMesh(contactMesh,true);
                        contactMesh.GetVertices(contactVertices);
                        TransformVertices(Matrix4x4.TRS(skin.transform.position,skin.transform.rotation,Vector3.one));
                        if(TryVertexContact(out candidate,out detail))
                        { correction=Mathf.Max(correction,candidate); found=true; continue; }
                        diagnostic+="; scaled bake: "+detail;
                    }
                    else if(renderer is MeshRenderer && renderer.GetComponent<MeshFilter>() is MeshFilter filter && filter.sharedMesh)
                    {
                        filter.sharedMesh.GetVertices(contactVertices);
                        TransformVertices(renderer.transform.localToWorldMatrix);
                        if(TryVertexContact(out candidate,out detail))
                        { correction=Mathf.Max(correction,candidate); found=true; continue; }
                        diagnostic=detail;
                    }
                }
                catch(Exception error) { diagnostic=error.GetType().Name+": "+error.Message; }
            }
            if(found) return true;
            // Toe/foot transforms remain valid even if the mesh cannot be read
            // or baked. Do not silently leave a visibly floating guide.
            foreach(var foot in feet)
            {
                if(!foot) continue;
                var p=foot.position;
                if((new Vector2(p.x-landingSurface.x,p.z-landingSurface.z)).sqrMagnitude>2.25f) continue;
                TrySurface(p,out var y);
                if(Mathf.Abs(p.y-y)>MaxGroundCorrection) continue;
                correction=Mathf.Max(correction,GroundCorrection(y,p.y));
                found=true;
            }
            if(!found && !reportedProbeFailure)
            {
                reportedProbeFailure=true;
                Debug.LogWarning("[AwakeningPath] Raven contact probe rejected: "+diagnostic);
            }
            return found;
        }

        private void CompleteLanding(float rootY,string source)
        {
            // Apply the absolute corrected position BEFORE exposing the body.
            // Never interpolate a visible raven through the air.
            var point=transform.position;
            point.y=LandingRootY(initialRootY,rootY-initialRootY);
            transform.position=point;
            contactFinished=true;
            foreach(var renderer in bodies) if(renderer) renderer.forceRenderingOff=false;
            Debug.Log("[AwakeningPath] Raven grounded before reveal: surface="+landingSurface.y.ToString("F3")
                +"; correction="+(point.y-initialRootY).ToString("F3")+"; source="+source);
            var callback=onLanded; onLanded=null;
            try { callback?.Invoke(); }
            catch(Exception error) { Debug.LogWarning("[AwakeningPath] Raven arrival presentation: "+error.Message); }
        }

        private void UpdateGroundContact()
        {
            if(contactFinished) return;
            if(!captured)
            {
                CompleteLanding(initialRootY+FallbackLandingOffset(stonePerch),"fallback; no captured body");
                return;
            }
            contactAge+=Mathf.Min(Time.deltaTime,.1f);
            // Give the native animation time to settle, while the body is
            // hidden. The same geometry probe that worked in the prior log
            // now runs entirely before the arrival visual and call.
            if(contactAge<nextContact) return;
            nextContact=contactAge+.16f;
            contactAttempts++;
            if(TryContactHeight(out var correction))
            {
                contactSamples[contactCount++]=LandingRootY(initialRootY,
                    transform.position.y+correction-initialRootY);
                if(contactCount==contactSamples.Length)
                {
                    Array.Sort(contactSamples);
                    CompleteLanding(contactSamples[1],"measured median");
                    return;
                }
            }
            if(contactAttempts<16) return;
            if(contactCount>0)
            {
                Array.Sort(contactSamples,0,contactCount);
                CompleteLanding(contactSamples[contactCount/2],"partial samples");
            }
            else CompleteLanding(initialRootY+FallbackLandingOffset(stonePerch),"calibrated fallback");
        }

        private void OnDestroy()
        {
            onLanded=null;
            if(contactMesh) Destroy(contactMesh);
        }

        private void LateUpdate()
        {
            // Animation curves can deactivate a nested mesh even when the
            // renderer itself is enabled. Repair only the selected body paths.
            foreach (var renderer in bodies)
            {
                if (!renderer) continue;
                if (!renderer.gameObject.activeInHierarchy || !renderer.enabled || (contactFinished && renderer.forceRenderingOff))
                {
                    if (!reportedRepair)
                    {
                        reportedRepair = true;
                        Debug.Log("[AwakeningPath] Restoring private raven body after animation: " + renderer.name);
                    }
                    for (var t = renderer.transform; t && t != transform; t = t.parent)
                        if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                    renderer.enabled = true;
                    renderer.forceRenderingOff = !contactFinished;
                }
                // Animation can change renderer flags; retain the reveal gate
                // until the final position has been assigned.
                if(!contactFinished) renderer.forceRenderingOff=true;
            }
            if(flightPose!=null) UpdateFlight();
            else
            {
                KeepBodyAtActor();
                UpdateGroundContact();
            }
        }
    }
}
