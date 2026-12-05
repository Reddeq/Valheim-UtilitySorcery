using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Experimental owner-authoritative physical proxy. The original character remains the sole
    // authoritative NPC (health, status effects, collision/hits, loot and ZDO).
    // No native corpse logic is ever allowed to run on the temporary proxy.
    [DefaultExecutionOrder(200)]
    internal sealed class LivingRagdollService : MonoBehaviour
    {
        private Character target;
        private Player caster;
        private ZNetView view;
        private Rigidbody body, anchor;
        private MonsterAI ai;
        private TelekinesisNetworkManager network;
        private GameObject holder, puppet;
        private Rigidbody[] limbs;
        private readonly List<Renderer> hidden = new List<Renderer>();
        private bool restoreAI, pull, finished, started, travelStopped;
        private Humanoid interruptedHumanoid;
        internal bool SuppressesAttacks => !observer && !finished && view && view.IsValid()
            && view.IsOwner() && target && !target.IsDead();
        private float deadline, remaining;
        private Vector3 anchorOffset;
        private Vector3[] limbPositions;
        private float nextDriftLog;
        private bool loggedGroundContact;
        private Vector3 initialRoot;
        private bool restoreFlightGravity, savedGravity;
        // Spectral humanoids also fly: the same bounded vertical tracking
        // avoids a fallen proxy snapping back to its original altitude.
        private bool Ghost => Profile?.Procedural?.IsGhost == true;
        private bool FrostTroll => Profile?.Procedural?.IsFrostTroll == true;
        private bool Wisp => Profile?.Procedural?.IsWisp == true;
        private bool Gjall => Profile?.Procedural?.IsGjall == true;
        private bool Winged => Profile?.Procedural?.IsWinged == true
            || Profile?.Procedural?.IsSpectral == true && !Ghost || Wisp || Gjall;
        private bool Serpentine => Profile?.Procedural?.IsSerpentine == true;
        private bool SoftBody => Profile?.Procedural?.IsSoftBody == true;
        private SoftBodyImpact softImpact;
        private SphereCollider softSphere;
        private Vector3 softCentreOffset;
        private bool loggedSoftGround;
        private Transform softVisual;
        private Vector3 softScale;
        private float softSquash, fromSquash, toSquash;

        private void SetSoftSquash(float value)
        {
            if (!SoftBody) return;
            softSquash = Mathf.Clamp(value, 0f, SoftBodyRagdollPlanner.MaxSquash);
            if (softVisual)
                softVisual.localScale = Vector3.Scale(softScale, SoftBodyRagdollPlanner.Shape(softSquash));
        }
        private float[] waterOffsets;
        private bool? lastSwimming;

        private LivingRagdollRecovery recovery;
        private LivingRagdollRecovery.Rig recoveryRig;
        internal LivingRagdollProfile Profile { get; private set; }
        private bool recoveryCompleted;
        internal bool Recovering => recovery != null && !finished;
        internal bool RecoveryCompleted => recoveryCompleted;
        private bool observer;
        private long observedOwner;
        private string operation;
        private float nextFrame, frameAt;
        private int frameSequence;
        private Vector3[] fromPositions, toPositions, sendPositions;
        private Quaternion[] fromRotations, toRotations, sendRotations;
        private string terminationReason = "disabled or destroyed";
        internal string TerminationReason => terminationReason;
        internal bool MatchesObserver(ZDOID id, long owner) => observer && observedOwner == owner && TargetId == id;
        private static bool WorldReady(TelekinesisNetworkManager network) =>
            network && network.Ready && network.Config.Enabled.Value && ZNet.instance && ZNetScene.instance;
        internal bool Active => started && !finished;
        internal ZDOID TargetId => view && view.IsValid() ? view.GetZDO().m_uid : ZDOID.None;
        internal string Operation => operation;
        private static bool Reject(TelekinesisNetworkManager network, string reason)
        {
            network?.Log.LogInfo("[LivingRagdoll] fallback: " + reason);
            return false;
        }
        private static string CleanName(string name) =>
            name != null && name.EndsWith("(Clone)", StringComparison.Ordinal)
                ? name.Substring(0, name.Length - "(Clone)".Length).TrimEnd() : name;

        internal static bool TryBegin(Character target, Player caster, Rigidbody body, bool pull, float travel,
            Vector3 direction, TelekinesisNetworkManager network, string id, out LivingRagdollService effect)
        {
            effect = null;
            LivingRagdollService candidate = null;
            try
            {
                if (!target || !caster || !body || !ZNetScene.instance || !ZNet.instance || !network)
                    return Reject(network, "missing character, body or world");
                var view = QuickThrowCombatTargeting.View(target);
                if (!view || !view.IsValid() || !view.IsOwner()) return Reject(network, "not native target owner");
                var original = TelekinesisNetworkObject.Prefab(view.GetZDO());
                var originalName = CleanName(original ? original.name : target.gameObject.name);
                var profile = LivingRagdollRegistry.Resolve(original);
                if (profile == null) return Reject(network, "unsupported prefab=" + originalName);
                if (!WorldReady(network) || !LivingRagdollRules.CanRun(network.Config.ExperimentalLivingRagdoll.Value, true, view.IsOwner()))
                    return Reject(network, "world/config/ownership gate");
                if (!network.CreatureForce.RagdollNetwork.CanBuildLocal(profile, false))
                    return Reject(network, "owner physics budget");
                if (body.isKinematic || travel <= .01f || target.GetComponent<LivingRagdollService>())
                    return Reject(network, "body/travel/busy gate; travel=" + travel);
                var prefab = profile.Prefab;
                if (!prefab) return Reject(network, "missing ragdoll prefab");
                network.Log.LogInfo("[LivingRagdoll] preparing " + originalName + " -> " + prefab.name + "; travel=" + travel);
                candidate = target.gameObject.AddComponent<LivingRagdollService>();
                candidate.target = target; candidate.caster = caster; candidate.body = body;
                candidate.view = view; candidate.network = network; candidate.pull = pull;
                candidate.remaining = travel; candidate.operation = id; candidate.Profile = profile;
                if (!candidate.Prepare(prefab, direction, travel))
                { candidate.Finish(); return false; }
                effect = candidate;
                network.Log.LogInfo("[LivingRagdoll] started " + originalName + "; limbs=" + candidate.limbs.Length);
                return true;
            }
            catch (Exception error)
            {
                if (candidate) candidate.Finish();
                network?.Log.LogWarning("[LivingRagdoll] setup exception; using normal force: " + error);
                return false;
            }
        }

        private bool Prepare(GameObject prefab, Vector3 direction, float travel)
        {
            ai = target.GetBaseAI() as MonsterAI;
            if (!ai || !ai.enabled) return Reject(network, "MonsterAI missing or disabled");
            if (!BuildProxy(prefab)) return false;
            anchorOffset = anchor.transform.position - body.position;
            float anchorLimit = FrostTroll || Gjall ? Profile.MaxOffset : 4f * Profile.Scale;
            if (!TelekinesisThrowMath.Finite(anchorOffset) || anchorOffset.sqrMagnitude > anchorLimit * anchorLimit)
                return Reject(network, "invalid torso offset=" + anchorOffset);
            // Preserve the live NPC's damage collider. Cosmetic limbs interact with
            // terrain, not their own hidden character or the player.
            var liveColliders = target.GetComponentsInChildren<Collider>(true);
            var playerColliders = caster.GetComponentsInChildren<Collider>(true);
            var proxyColliders = puppet.GetComponentsInChildren<Collider>(true);
            if (proxyColliders.Length == 0) return Reject(network, "no proxy colliders");
            foreach (var collider in proxyColliders)
                if (collider.isTrigger) collider.enabled = false;
            holder.SetActive(true); puppet.SetActive(true);
            foreach (var collider in proxyColliders)
            {
                if (!collider.enabled || !collider.gameObject.activeInHierarchy) continue;
                foreach (var other in liveColliders) if (other && other.enabled) Physics.IgnoreCollision(collider, other);
                foreach (var other in playerColliders) if (other && other.enabled) Physics.IgnoreCollision(collider, other);
            }
            if (Profile.Procedural != null)
                for (var a = 0; a < proxyColliders.Length; a++)
                    for (var b = a + 1; b < proxyColliders.Length; b++)
                        if (proxyColliders[a] && proxyColliders[b])
                            Physics.IgnoreCollision(proxyColliders[a], proxyColliders[b]);
            var velocity = (pull ? -direction : direction) * LivingRagdollRules.LaunchSpeed(travel)
                + Vector3.up * (Profile.Procedural?.AnimatedPositions == true ? 0f : 1.25f);
            // A giant needs a coherent whole-body tipping impulse. Giving
            // every segment the same linear velocity and twisting only the
            // pelvis tends to drag the rig upright until recovery.
            var frostPivot = Vector3.zero;
            var frostSpin = Vector3.zero;
            if (FrostTroll)
            {
                float mass = 0f;
                foreach (var limb in limbs)
                    if (limb) { frostPivot += limb.worldCenterOfMass * limb.mass; mass += limb.mass; }
                frostPivot = mass > 0f ? frostPivot / mass : anchor.worldCenterOfMass;
                var flatVelocity = new Vector3(velocity.x,0f,velocity.z);
                frostSpin = Vector3.Cross(Vector3.up,flatVelocity.normalized)
                    * Mathf.Min(1.35f, flatVelocity.magnitude * .22f);
                network.Log.LogInfo("[LivingRagdoll] frost troll launch; anchor=" + anchor.name
                    + "; anchorOffset=" + anchorOffset + "; pivot=" + frostPivot
                    + "; spin=" + frostSpin.magnitude + "; duration=" + Profile.KnockdownDuration);
            }
            int activeBodies = 0;
            foreach (var limb in limbs)
            {
                if (!limb.gameObject.activeInHierarchy) continue;
                limb.isKinematic = false; limb.useGravity = true;
                if (Serpentine)
                {
                    float distance = (limb.position - anchor.position).magnitude;
                    limb.linearVelocity = velocity * LivingRagdollRules.AxialLaunchFactor(distance, Profile.Procedural.Extent);
                }
                else if (FrostTroll)
                {
                    var rotational = Vector3.ClampMagnitude(Vector3.Cross(frostSpin,
                        limb.worldCenterOfMass - frostPivot), 8f);
                    limb.linearVelocity = velocity + rotational;
                    limb.angularVelocity = frostSpin;
                }
                else limb.linearVelocity = velocity;
                activeBodies++;
            }
            if (!anchor.gameObject.activeInHierarchy || activeBodies < (SoftBody ? 1 : 3))
                return Reject(network, "inactive physics rig; active bodies=" + activeBodies);
            if (SoftBody && !Wisp)
            {
                softImpact = anchor.gameObject.AddComponent<SoftBodyImpact>();
                anchor.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
            Physics.SyncTransforms();
            if (Serpentine)
            {
                waterOffsets = new float[limbs.Length];
                for (int i = 0; i < limbs.Length; i++)
                    waterOffsets[i] = Mathf.Clamp(limbs[i].position.y - body.position.y,
                        -Profile.MaxOffset, Profile.MaxOffset);
            }
            if (!FrostTroll)
                anchor.angularVelocity = Vector3.Cross(Vector3.up, velocity.normalized)
                    * (Gjall ? 1.4f : Wisp ? 3f : SoftBody ? 4f : Serpentine ? 1f : Profile.Procedural?.IsSpectral == true ? 2f
                        : Profile.Procedural?.IsSmallCreature == true ? 1.5f
                        : Profile.Procedural?.IsArthropod == true ? 2f : 3f);
            // Commit the attack lock only after the proxy passed setup.
            // Abort the current attack before hiding the live character.
            if (target is Humanoid humanoid)
            {
                if (!LivingRagdollAttackHooks.Available)
                    return Reject(network, "native attack interruption unavailable");
                interruptedHumanoid = humanoid;
                if (!LivingRagdollAttackHooks.Lock(humanoid, this, network.Log))
                    return Reject(network, "native attack interruption failed");
            }
            restoreAI = ai.enabled; ai.enabled = false;
            HideOriginal();
            var liveVelocity = body.linearVelocity;
            if (Winged)
            {
                savedGravity = body.useGravity;
                restoreFlightGravity = true;
                body.useGravity = false;
                body.linearVelocity = Vector3.zero;
            }
            else body.linearVelocity = new Vector3(0, liveVelocity.y, 0);
            initialRoot = body.position;
            deadline = Time.realtimeSinceStartup + Profile.KnockdownDuration;
            started = true;
            return true;
        }

        private void HideOriginal()
        {
            int preservedGhostEffects=0;
            foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled) continue;
                // The procedural proxy contains skin and equipment, not
                // the native spirit's particle aura. Leave that cosmetic
                // effect on the authoritative creature instead of extinguishing it.
                if ((Ghost || Wisp || Gjall) && (renderer is ParticleSystemRenderer || renderer is TrailRenderer
                    || Wisp && !(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)))
                { preservedGhostEffects++; continue; }
                if (Wisp && Profile.Procedural.StaticMeshes.Count == 0 && Profile.Procedural.Skins.Count == 0)
                { preservedGhostEffects++; continue; }
                hidden.Add(renderer); renderer.enabled = false;
            }
            if (Ghost || Wisp || Gjall) network.Log.LogInfo("[LivingRagdoll] preserved effect renderers=" + preservedGhostEffects);
        }

        private bool BuildProxy(GameObject prefab)
        {
            // Clone under an inactive parent so Ragdoll.Awake/ZNetView.Awake cannot
            // register a corpse or schedule loot. Remove scripts before activation.
            holder = new GameObject("UtilitySorcery_LivingRagdoll");
            holder.SetActive(false);
            if (Profile.Procedural != null)
            {
                // Construct a render-only hierarchy from scratch. Never clone
                // the live Character or instantiate its networked prefab.
                if (!ProceduralRagdollBuilder.TryBuild(Profile.Procedural, target, holder.transform,
                    out puppet, out limbs, out anchor, out var diagnostic))
                    return Reject(network, "procedural build: " + diagnostic);
                limbPositions = new Vector3[limbs.Length];
                recoveryRig = LivingRagdollRecovery.CaptureRig(target, puppet, limbs);
                if (recoveryRig == null) return Reject(network, "procedural recovery reference invalid");
                var equipmentRenderers = ProceduralRagdollBuilder.CopyLivePose(Profile.Procedural, target, puppet.transform,
                    out var liveByProxy, out var looseMeshes, out var visualReport);
                var recoveryPoseBones = recoveryRig.BindProceduralPose(liveByProxy, Profile.Procedural.AnimatedPositions);
                if (SoftBody && Profile.Procedural.SoftVisualRoot)
                {
                    foreach (var reference in recoveryRig.Bones)
                        if (reference.Proxy && reference.Proxy.parent == puppet.transform
                            && reference.Proxy.name == Profile.Procedural.SoftVisualRoot.name)
                        {
                            if (softVisual) { softVisual = null; break; }
                            softVisual = reference.Proxy;
                            softScale = reference.Scale;
                        }
                    recoveryRig.SoftVisual = softVisual;
                    network.Log.LogInfo("[LivingRagdoll] soft body visual squash=" + (softVisual != null));
                }
                // Owner and observer both calibrate the same local pivot before
                // activation; the observer must recover around that pivot too.
                if (SoftBody && !PrepareSoftCollider())
                    return Reject(network, "invalid soft body support collider");
                if (visualReport != null) network.Log.LogInfo("[LivingRagdoll] "
                    + (Profile.Procedural.IsSerpentine ? "serpentine visuals: " : "golem visuals: ") + visualReport);
                network.Log.LogInfo("[LivingRagdoll] procedural " + Profile.Procedural.Kind + " built " + prefab.name
                    + "; limbs=" + limbs.Length + "; anchor=" + anchor.name
                    + "; equipmentRenderers=" + equipmentRenderers + "; looseMeshes=" + looseMeshes
                    + "; animatedRecoveryBones=" + recoveryPoseBones);
                return true;
            }
            puppet = Instantiate(prefab, target.transform.position, target.transform.rotation, holder.transform);
            puppet.SetActive(false);
            // Remove native corpse behaviours first, then network views. Multiple
            // passes handle RequireComponent relationships; null missing scripts do
            // not count as executable behaviour. Never activate a partially stripped clone.
            for (var pass = 0; pass < 3; pass++)
            {
                foreach (var script in puppet.GetComponentsInChildren<MonoBehaviour>(true))
                    if (script && !(script is ZNetView)) DestroyImmediate(script);
                foreach (var script in puppet.GetComponentsInChildren<ZNetView>(true))
                    if (script) DestroyImmediate(script);
                bool hasScripts = false;
                foreach (var script in puppet.GetComponentsInChildren<MonoBehaviour>(true))
                    if (script) { hasScripts = true; break; }
                if (!hasScripts) break;
            }
            foreach (var script in puppet.GetComponentsInChildren<MonoBehaviour>(true))
                if (script) return Reject(network, "could not strip script=" + script.GetType().FullName);
            foreach (var animator in puppet.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            foreach (var source in puppet.GetComponentsInChildren<AudioSource>(true)) source.enabled = false;
            foreach (var particles in puppet.GetComponentsInChildren<ParticleSystem>(true))
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            limbs = puppet.GetComponentsInChildren<Rigidbody>(true);
            limbPositions = new Vector3[limbs.Length];
            var joints = puppet.GetComponentsInChildren<Joint>(true).Length;
            if (limbs.Length < 3 || limbs.Length > LivingRagdollRules.MaxLimbs || limbs.Length != Profile.LimbCount || joints < 2)
                return Reject(network, "invalid physics rig; bodies=" + limbs.Length + "; joints=" + joints);
            // Record the native authored hierarchy before the initial animated
            // pose matching or any physics. Do not copy live skeleton transforms
            // into this recovery reference.
            recoveryRig = LivingRagdollRecovery.CaptureRig(target, puppet, limbs);
            // Match unique bone names where possible, so the corpse begins near the
            // living animated pose. Missing names retain the native ragdoll rest pose.
            var liveBones = new Dictionary<string, Transform>(StringComparer.Ordinal);
            var duplicates = new HashSet<string>(StringComparer.Ordinal);
            foreach (var bone in target.GetComponentsInChildren<Transform>(true))
            {
                if (liveBones.ContainsKey(bone.name)) duplicates.Add(bone.name);
                else liveBones.Add(bone.name, bone);
            }
            foreach (var limb in limbs)
            {
                if (!duplicates.Contains(limb.name) && liveBones.TryGetValue(limb.name, out var bone))
                    limb.transform.SetPositionAndRotation(bone.position, bone.rotation);
                if (!anchor || limb.mass > anchor.mass) anchor = limb;
                limb.isKinematic = true;
            }
            return anchor != null;
        }

        internal static LivingRagdollService Observe(Character target, TelekinesisNetworkManager network, string id, long owner, LivingRagdollFrame frame)
        {
            LivingRagdollService candidate = null;
            try
            {
                var view = QuickThrowCombatTargeting.View(target);
                if (!target || target.IsDead() || !view || !view.IsValid() || view.IsOwner()
                    || ZNet.instance.IsDedicated() || target.GetComponent<LivingRagdollService>()) return null;
                var original = TelekinesisNetworkObject.Prefab(view.GetZDO());
                var profile = LivingRagdollRegistry.Resolve(original);
                var prefab = profile?.Prefab;
                if (!prefab || frame.Positions.Length != profile.LimbCount || !frame.Valid(profile.MaxOffset, profile.Procedural?.IsSoftBody == true)
                    || !network.CreatureForce.RagdollNetwork.CanBuildLocal(profile, true)) return null;
                candidate = target.gameObject.AddComponent<LivingRagdollService>();
                candidate.target = target; candidate.view = view; candidate.network = network;
                candidate.observer = true; candidate.operation = id; candidate.observedOwner = owner; candidate.Profile = profile;
                if (!candidate.BuildProxy(prefab) || candidate.limbs.Length != frame.Positions.Length)
                { candidate.Finish(); return null; }
                foreach (var collider in candidate.puppet.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var limb in candidate.limbs) { limb.isKinematic = true; limb.detectCollisions = false; limb.useGravity = false; }
                candidate.fromPositions = new Vector3[candidate.limbs.Length];
                candidate.toPositions = new Vector3[candidate.limbs.Length];
                candidate.fromRotations = new Quaternion[candidate.limbs.Length];
                candidate.toRotations = new Quaternion[candidate.limbs.Length];
                candidate.holder.SetActive(true); candidate.puppet.SetActive(true);
                candidate.started = true;
                candidate.AcceptPose(frame, true);
                candidate.HideOriginal();
                network.Log.LogInfo("[LivingRagdoll] observer started " + id + "; owner=" + owner + "; limbs=" + candidate.limbs.Length);
                return candidate;
            }
            catch (Exception error)
            {
                if (candidate) candidate.Finish();
                network.Log.LogWarning("[LivingRagdoll] observer setup: " + error.Message);
                return null;
            }
        }

        internal void AcceptPose(LivingRagdollFrame frame, bool first = false)
        {
            if (!observer || !Active || frame.Sequence <= frameSequence || frame.Positions.Length != limbs.Length) return;
            frameSequence = frame.Sequence;
            fromSquash = first ? frame.Squash : softSquash;
            toSquash = frame.Squash;
            frameAt = Time.realtimeSinceStartup;
            deadline = frameAt + LivingRagdollRules.FrameTimeout;
            for (var n = 0; n < limbs.Length; n++)
            {
                fromPositions[n] = first ? frame.Root + frame.Positions[n] : limbs[n].transform.position;
                fromRotations[n] = first ? frame.Rotations[n] : limbs[n].transform.rotation;
                toPositions[n] = frame.Root + frame.Positions[n];
                toRotations[n] = frame.Rotations[n];
            }
            if (first) RenderPose(1f);
        }

        private void RenderPose(float fraction)
        {
            for (var n = 0; n < limbs.Length; n++)
                if (limbs[n]) limbs[n].transform.SetPositionAndRotation(
                    Vector3.Lerp(fromPositions[n], toPositions[n], fraction),
                    Quaternion.Slerp(fromRotations[n], toRotations[n], fraction));
            if (SoftBody) SetSoftSquash(Mathf.Lerp(fromSquash, toSquash, fraction));
        }

        private void LateUpdate()
        {
            if (!Active || !observer && !Recovering) return;
            try
            {
                if (!WorldReady(network) || !network.Config.ExperimentalLivingRagdoll.Value)
                { End("world or config disabled"); return; }
                if (!target || target.IsDead() || target.IsTamed())
                { End("target dead, tamed or unloaded"); return; }
                if (!view || !view.IsValid() || (observer ? view.IsOwner() || view.GetZDO().GetOwner() != observedOwner : !view.IsOwner()))
                { End("native ownership changed or view lost"); return; }
                if (Recovering)
                {
                    if (recovery.UpdatePose())
                    {
                        recoveryCompleted = true;
                        terminationReason = "recovery complete";
                        network.Log.LogInfo("[LivingRagdoll] recovery complete " + operation);
                        Finish();
                    }
                    return;
                }
                if (Time.realtimeSinceStartup >= deadline) { End("observer frame timeout"); return; }
                RenderPose(Mathf.Clamp01((Time.realtimeSinceStartup - frameAt) / LivingRagdollRules.FrameInterval));
            }
            catch (Exception error)
            {
                network?.Log.LogWarning("[LivingRagdoll] recovery/observer pose failed: " + error.Message);
                Finish();
            }
        }

        // The last authoritative snapshot starts a local, cosmetic blend on
        // observers. Keep their currently displayed pose to avoid snapping over
        // the final interpolation interval.
        internal void ReceiveRecovery(LivingRagdollFrame frame)
        {
            if (!observer || !Active || Recovering || frame.Sequence <= frameSequence
                || frame.Positions.Length != limbs.Length) return;
            frameSequence = frame.Sequence;
            // The final packet is a phase signal. Blend from the last rendered
            // local pose, never apply another independent world-bone snapshot.
            if (!BeginRecovery()) Finish();
        }

        private bool BeginRecovery()
        {
            if (!Active || Recovering) return false;
            try
            {
                if (!LivingRagdollRecovery.TryCreate(target, puppet, limbs, recoveryRig, Profile, out recovery))
                {
                    network.Log.LogInfo("[LivingRagdoll] recovery fallback: missing or invalid reference rig");
                    return false;
                }
                network.Log.LogInfo("[LivingRagdoll] recovery started " + operation + "; localHierarchy=" + recovery.BoneCount
                    + "; observer=" + observer);
                return true;
            }
            catch (Exception error)
            {
                network.Log.LogWarning("[LivingRagdoll] recovery setup: " + error.Message);
                return false;
            }
        }

        private void StartOwnerRecovery()
        {
            if (SoftBody && !Wisp)
            {
                SupportSoftBody();
                network.Log.LogInfo("[LivingRagdoll] soft body recovery; rootGap="
                    + (anchor.position-body.position) + "; centreGap="
                    + (SoftCentre()-body.position-softCentreOffset) + "; squash=" + softSquash);
            }
            if (FrostTroll)
            {
                var plan = Profile.Procedural;
                Rigidbody hipBody=null, chestBody=null;
                foreach (var limb in limbs)
                {
                    if (!limb) continue;
                    if (limb.name == "Spine0") hipBody=limb;
                    else if (limb.name == "Spine2") chestBody=limb;
                }
                float torsoTilt = hipBody && chestBody
                    ? Vector3.Angle(Vector3.up,chestBody.position-hipBody.position) : -1f;
                network.Log.LogInfo("[LivingRagdoll] frost troll recovery; torsoTilt=" + torsoTilt
                    + "; anchorGap=" + (anchor.position-anchorOffset-body.position)
                    + "; extent=" + plan.Extent);
            }
            if (Ghost)
                network.Log.LogInfo("[LivingRagdoll] ghost recovery; heightChange=" + (body.position.y - initialRoot.y)
                    + "; verticalGap=" + (anchor.position.y - anchorOffset.y - body.position.y));
            if (Winged)
                network.Log.LogInfo("[LivingRagdoll] winged recovery; heightChange=" + (body.position.y - initialRoot.y)
                    + "; verticalGap=" + (anchor.position.y - anchorOffset.y - body.position.y));
            if (Serpentine)
            {
                float maxDistance = 0f, maxBend = 0f, maxJointGap = 0f;
                foreach (var limb in limbs)
                {
                    if (!limb) continue;
                    maxDistance = Mathf.Max(maxDistance, (limb.position - body.position).magnitude);
                    var joint = limb.GetComponent<CharacterJoint>();
                    if (!joint || !joint.connectedBody) continue;
                    maxJointGap = Mathf.Max(maxJointGap, (joint.transform.TransformPoint(joint.anchor)
                        - joint.connectedBody.transform.TransformPoint(joint.connectedAnchor)).magnitude);
                    maxBend = Mathf.Max(maxBend, limb.angularVelocity.magnitude);
                }
                network.Log.LogInfo("[LivingRagdoll] serpentine recovery; maxOffset=" + maxDistance
                    + "; maxJointGap=" + maxJointGap + "; maxAngularSpeed=" + maxBend
                    + "; swimming=" + target.IsSwimming());
            }
            // Capture before freezing the proxy. The same final physical pose
            // initializes observers; no per-frame traffic is needed during blend.
            var haveFrame = TryFrame(out var frame, true);
            if (!BeginRecovery()) { End("knockdown complete; no recovery rig"); return; }
            if (haveFrame)
                network.CreatureForce.RagdollNetwork.SendRecovery(this, frame);
        }

        internal bool TryFrame(out LivingRagdollFrame frame, bool force = false)
        {
            frame = null;
            if (observer || !Active || Recovering || !body || !view || !view.IsValid() || !view.IsOwner()
                || !force && Time.realtimeSinceStartup < nextFrame || frameSequence >= LivingRagdollRules.MaxFrames) return false;
            nextFrame = Time.realtimeSinceStartup + LivingRagdollRules.FrameInterval;
            var root = body.position;
            // Send serializes synchronously into a fresh ZPackage. The owner
            // has no outstanding reference to these buffers after Send returns.
            if (sendPositions == null || sendPositions.Length != limbs.Length)
            { sendPositions = new Vector3[limbs.Length]; sendRotations = new Quaternion[limbs.Length]; }
            var positions = sendPositions; var rotations = sendRotations;
            for (var n = 0; n < limbs.Length; n++)
            {
                if (!limbs[n]) return false;
                positions[n] = limbs[n].position - root; rotations[n] = limbs[n].rotation;
            }
            var candidate = new LivingRagdollFrame(frameSequence + 1, root, positions, rotations, SoftBody ? softSquash : 0f);
            if (!candidate.Valid(Profile.MaxOffset, SoftBody)) return false;
            frameSequence++; frame = candidate; return true;
        }

        private void FixedUpdate()
        {
            if (observer || !started || finished) return;
            try
            {
                if (!WorldReady(network) || !network.Config.ExperimentalLivingRagdoll.Value)
                { End("world or config disabled"); return; }
                if (!target || target.IsDead() || target.IsTamed())
                { End("target dead, tamed or unloaded"); return; }
                if (!view || !view.IsValid() || !view.IsOwner())
                { End("native ownership changed or view lost"); return; }
                if (!caster || caster.IsDead() || !BaseAI.IsEnemy(target, caster) || !body || body.isKinematic || !anchor)
                { End("caster or physics gate"); return; }
                if (Recovering)
                {
                    // Hold the original's horizontal movement until the visual
                    // get-up ends. Preserve gravity and native damage handling.
                    var recoveringVelocity = body.linearVelocity;
                    if (Winged) { body.useGravity = false; body.linearVelocity = Vector3.zero; }
                    else body.linearVelocity = new Vector3(0, recoveringVelocity.y, 0);
                    return;
                }
                if (SoftBody && !Wisp) SetSoftSquash(softImpact ? softImpact.Current : 0f);
                if (Time.realtimeSinceStartup >= deadline) { StartOwnerRecovery(); return; }
                if (Winged)
                {
                    AdvanceWinged();
                    network.CreatureForce.RagdollNetwork.SendPose(this);
                    return;
                }
                // The live NPC is the authority for collision/ward permissions. A
                // visual proxy drifting faster than its collider is NOT a reason to
                // restore animation. Keep the rig near the last legal root instead.
                var desired = SoftBody ? SoftCentre() - softCentreOffset - body.position
                    : anchor.position - anchorOffset - body.position;
                desired.y = 0;
                if (!TelekinesisThrowMath.Finite(desired))
                { End("invalid proxy position"); return; }
                var velocity = body.linearVelocity;
                body.linearVelocity = new Vector3(0, velocity.y, 0);
                if (!travelStopped && remaining <= .005f) StopTravel("distance limit");
                var commandedVelocity = Vector3.zero;
                if (!travelStopped)
                {
                    var allowance = remaining;
                    var direction = desired.normalized;
                    float step;
                    if (pull)
                    {
                        // Pull is sustained magic, not a ballistic impulse. The
                        // native character determines a legal route toward the
                        // caster even when the physical proxy loses momentum.
                        var toward = caster.transform.position - body.position; toward.y = 0;
                        direction = toward.normalized;
                        allowance = CreatureForceRules.PullTravel(toward.magnitude, remaining);
                        if (allowance <= .005f) StopTravel("minimum pull separation");
                        step = LivingRagdollRules.PullStep(toward.magnitude, remaining, Time.fixedDeltaTime);
                    }
                    else step = Mathf.Min(allowance, desired.magnitude, CreatureForceRules.Speed * Time.fixedDeltaTime);
                    if (!travelStopped && step > .005f)
                    {
                        var blocker = string.Empty;
                        var start = body.position;
                        var groundLift = 0f;
                        var requestedStep = step;
                        Collider terrainContact = null;
                        // Resolve ordinary obstacles independently of the ground.
                        // A horizontal capsule sweep commonly grazes the heightmap
                        // when its foot is already touching the ground.
                        foreach (var hit in body.SweepTestAll(direction, requestedStep + .03f, QueryTriggerInteraction.Ignore))
                        {
                            if (!hit.collider || hit.collider.transform.IsChildOf(holder.transform)
                                || hit.collider.transform.IsChildOf(target.transform)) continue;
                            var legalStep = Mathf.Max(0, hit.distance - .03f);
                            if (legalStep >= requestedStep) continue;
                            if (IsWorldTerrain(hit.collider))
                            {
                                terrainContact = hit.collider;
                                continue;
                            }
                            if (legalStep >= step) continue;
                            step = legalStep; blocker = hit.collider.name;
                        }
                        // Ignore only verified walkable ground; never ignore an
                        // entire terrain collider blindly (it can contain cliffs).
                        if (terrainContact && step > .005f)
                        {
                            if (!TryGroundStep(terrainContact, start, direction, step, out groundLift))
                            {
                                blocker = "Terrain (steep or unverified surface)";
                                step = 0;
                            }
                            else if (!loggedGroundContact)
                            {
                                loggedGroundContact = true;
                                network.Log.LogInfo("[LivingRagdoll] traversing walkable terrain; lift=" + groundLift);
                            }
                        }
                        var end = start + direction * step + Vector3.up * groundLift;
                        var radius = target.GetCollider() ? target.GetCollider().bounds.extents.x : .3f;
                        if (step <= .005f) StopTravel("sweep blocked: " + blocker);
                        else if (!TelekinesisPermissions.Allowed(caster.GetPlayerID(), start, end, radius, true))
                            StopTravel("ward boundary");
                        else
                        {
                            var separation = end - caster.transform.position; separation.y = 0;
                            if (pull && separation.magnitude < CreatureForceRules.MinimumPullDistance)
                                StopTravel("minimum pull separation");
                            else
                            {
                                body.MovePosition(end);
                                if (pull) commandedVelocity = direction * (step / Time.fixedDeltaTime);
                                remaining -= step;
                                if (remaining <= .005f) StopTravel("distance limit");
                            }
                        }
                    }
                }
                ConstrainProxy(desired, commandedVelocity, Ghost ? anchor.position.y-anchorOffset.y-body.position.y : 0f);
                if (Serpentine) SupportSwimmingRig();
                if (SoftBody) SupportSoftBody();
                network.CreatureForce.RagdollNetwork.SendPose(this);
            }
            catch (Exception error)
            { network?.Log.LogWarning("Living ragdoll recovery: " + error.Message); Finish(); }
        }

        // The soft body rotates around an offset centre of mass. Track its
        // sphere centre instead of its rotating, foot-level transform origin.
        private Vector3 SoftCentre() => anchor.position + anchor.rotation *
            Vector3.Scale(anchor.centerOfMass, anchor.transform.lossyScale);

        private bool PrepareSoftCollider()
        {
            softSphere = puppet.GetComponentInChildren<SphereCollider>(true);
            var native = target.GetCollider();
            if (!softSphere || !native || !native.enabled || !anchor) return false;
            Physics.SyncTransforms();
            var bounds = native.bounds;
            float nativeRadius = SoftBodyRagdollPlanner.SupportRadius(bounds.extents);
            float scale = Mathf.Abs(softSphere.transform.lossyScale.x);
            if (!TelekinesisBalance.Finite(scale) || scale < .00001f || nativeRadius < .035f || nativeRadius > 4f
                || !TelekinesisThrowMath.Finite(bounds.center)) return false;
            float authoredRadius = softSphere.radius * scale;
            // The authored renderer bounds are an animation envelope, not
            // the contact surface. P7.1 enlarged BlobElite from 1.20 to
            // 1.52m; ground support then held the entire mesh in the air.
            // Match the native collider instead of that conservative envelope.
            float radius = nativeRadius;
            if (!TelekinesisBalance.Finite(radius) || radius > 4f) return false;
            // Keep the sphere aligned to the actual live damage collider
            // rather than the potentially stale skinned renderer bounds.
            softSphere.transform.position = bounds.center;
            softSphere.radius = radius / scale;
            anchor.centerOfMass = anchor.transform.InverseTransformPoint(bounds.center);
            softCentreOffset = bounds.center - (body ? body.position : target.transform.position);
            recoveryRig.SoftCentreLocal = anchor.centerOfMass;
            Physics.SyncTransforms();
            network.Log.LogInfo("[LivingRagdoll] soft body collider; radius=" + radius
                + "; authoredRadius=" + authoredRadius + "; nativeExtents=" + bounds.extents
                + "; centreOffset=" + softCentreOffset);
            return TelekinesisThrowMath.Finite(softCentreOffset)
                && TelekinesisThrowMath.Finite(recoveryRig.SoftCentreLocal);
        }

        private void SupportSoftBody()
        {
            if (!anchor || !softSphere || !body || anchor.isKinematic) return;
            var centre = SoftCentre();
            if (!TelekinesisThrowMath.Finite(centre)) return;
            float radius = softSphere.radius * Mathf.Abs(softSphere.transform.lossyScale.x);
            var native = target.GetCollider();
            if (!native || !TelekinesisBalance.Finite(radius) || radius <= 0f) return;
            var foot = native.bounds.min.y;
            // Limit divergence from the real damage collider even if a
            // terrain collision was missed. Native falling still works.
            float expectedY = body.position.y + softCentreOffset.y;
            float minimumY = expectedY - .35f;
            float maximumY = expectedY + Mathf.Max(.65f, radius);
            // Probe only verified native terrain near the authoritative foot.
            // Do not snap to distant ground below a cliff or through a floor.
            var rayOrigin = new Vector3(centre.x, foot + .85f, centre.z);
            float highest = float.NegativeInfinity;
            foreach (var hit in Physics.RaycastAll(rayOrigin, Vector3.down, 1.7f, ~0, QueryTriggerInteraction.Ignore))
                if (IsWorldTerrain(hit.collider) && hit.normal.y >= .4f
                    && Mathf.Abs(hit.point.y-foot) <= .55f)
                    highest = Mathf.Max(highest, hit.point.y);
            if (TelekinesisBalance.Finite(highest))
                minimumY = Mathf.Max(minimumY, highest + radius + .015f);
            float correction = Mathf.Clamp(centre.y,minimumY,Mathf.Max(minimumY,maximumY))-centre.y;
            if (Mathf.Abs(correction) <= .005f) return;
            anchor.position += Vector3.up * correction;
            var velocity = anchor.linearVelocity;
            if (velocity.y * correction < 0f)
            {
                velocity.y = 0f;
                anchor.linearVelocity = velocity;
            }
            if (!loggedSoftGround)
            {
                loggedSoftGround = true;
                network.Log.LogInfo("[LivingRagdoll] soft body vertical support; correction=" + correction
                    + "; terrain=" + TelekinesisBalance.Finite(highest));
            }
        }

        // Use the native swimming state and current authoritative root height,
        // not an assumed global ocean plane (caves and shorelines differ).
        // Each segment gets soft vertical support, retaining angular dynamics.
        // On land native gravity is unchanged.
        private void SupportSwimmingRig()
        {
            if (waterOffsets == null || !body || !target) return;
            bool swimming = target.IsSwimming();
            if (lastSwimming != swimming)
            {
                lastSwimming = swimming;
                network.Log.LogInfo("[LivingRagdoll] serpentine support; swimming=" + swimming
                    + "; rootY=" + body.position.y + "; limbs=" + limbs.Length);
            }
            if (!swimming) return;
            for (int i = 0; i < limbs.Length; i++)
            {
                var limb = limbs[i];
                if (!limb || limb.isKinematic) continue;
                float error = body.position.y + waterOffsets[i] - limb.position.y;
                float lift = LivingRagdollRules.SwimmingLift(error, limb.linearVelocity.y, Physics.gravity.y,
                    Profile.Procedural.Extent > 10f ? .35f : .65f);
                limb.AddForce(Vector3.up * lift, ForceMode.Acceleration);
            }
        }

        // A flying NPC otherwise stays at its pre-impact altitude while its
        // physical copy falls. Track the physical core with the real damage
        // collider, continuing vertical movement even when horizontal travel
        // has ended. One collision-checked MovePosition per physics tick.
        private void AdvanceWinged()
        {
            var start = body.position;
            var offset = Wisp ? SoftCentre() - softCentreOffset - start : anchor.position - anchorOffset - start;
            if (!TelekinesisThrowMath.Finite(offset))
            { End("invalid winged core position"); return; }
            body.useGravity = false;
            body.linearVelocity = Vector3.zero;
            var horizontalOffset = new Vector3(offset.x, 0, offset.z);
            Vector3 horizontal = Vector3.zero;
            if (!travelStopped && remaining <= .005f) StopTravel("distance limit");
            if (!travelStopped)
            {
                if (pull)
                {
                    var toward = caster.transform.position - start; toward.y = 0;
                    var step = LivingRagdollRules.PullStep(toward.magnitude, remaining, Time.fixedDeltaTime);
                    if (step <= .005f) StopTravel("minimum pull separation");
                    else horizontal = toward.normalized * step;
                }
                else horizontal = Vector3.ClampMagnitude(horizontalOffset,
                    Mathf.Min(remaining, CreatureForceRules.Speed * Time.fixedDeltaTime));
            }
            float vertical = LivingRagdollRules.WingedVerticalStep(offset.y, Time.fixedDeltaTime);
            var descent = Vector3.up * vertical;
            var combined = horizontal + descent;
            var accepted = SafeWingedStep(start, combined);
            // A wall that blocks the impulse must not arrest the fall.
            // If the combined sweep cannot progress, try vertical alone;
            // otherwise retain only legal horizontal movement.
            if (accepted.sqrMagnitude < combined.sqrMagnitude * .95f)
            {
                var down = SafeWingedStep(start, descent);
                var flat = SafeWingedStep(start, horizontal);
                if (Mathf.Abs(down.y) > Mathf.Abs(accepted.y) + .005f) accepted = down;
                else if (Mathf.Abs(vertical) < .005f && flat.sqrMagnitude > accepted.sqrMagnitude) accepted = flat;
            }
            var movedHorizontal = new Vector3(accepted.x, 0, accepted.z);
            if (horizontal.sqrMagnitude > .000025f && movedHorizontal.sqrMagnitude <= .000025f)
                StopTravel("winged horizontal sweep or ward blocked");
            remaining = Mathf.Max(0, remaining - movedHorizontal.magnitude);
            if (!travelStopped && remaining <= .005f) StopTravel("distance limit");
            var end = start + accepted;
            if (accepted.sqrMagnitude > .000001f) body.MovePosition(end);
            var error = Wisp ? SoftCentre() - softCentreOffset - end : anchor.position - anchorOffset - end;
            var flatError = new Vector3(error.x, 0, error.z);
            var command = pull ? movedHorizontal / Mathf.Max(.001f, Time.fixedDeltaTime) : Vector3.zero;
            ConstrainProxy(flatError, command, error.y);
        }

        private Vector3 SafeWingedStep(Vector3 start, Vector3 step)
        {
            if (!TelekinesisThrowMath.Finite(step) || step.sqrMagnitude <= .000001f) return Vector3.zero;
            float length = step.magnitude;
            var direction = step / length;
            float allowed = length;
            foreach (var hit in body.SweepTestAll(direction, length + .015f, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider || hit.collider.transform.IsChildOf(holder.transform)
                    || hit.collider.transform.IsChildOf(target.transform)) continue;
                allowed = Mathf.Min(allowed, Mathf.Max(0, hit.distance - .015f));
            }
            var actual = direction * allowed;
            var radius = target.GetCollider() ? target.GetCollider().bounds.extents.x : .3f;
            if (!TelekinesisPermissions.Allowed(caster.GetPlayerID(), start, start + actual, radius, true))
                return Vector3.zero;
            return actual;
        }

        // Only native world terrain can qualify for ground handling. All other
        // colliders (including rocks, buildings and characters) remain obstacles.
        private static bool IsWorldTerrain(Collider collider) =>
            collider && (collider is TerrainCollider || collider.GetComponentInParent<Heightmap>()
                || collider.gameObject.layer == LayerMask.NameToLayer("terrain"));

        private bool TryGroundStep(Collider terrain, Vector3 start, Vector3 direction, float step, out float lift)
        {
            lift = 0;
            var shape = target.GetCollider();
            if (!shape) return false;
            var foot = shape.bounds.min.y;
            // Sample the heightmap below the feet and along the proposed path,
            // including the leading edge of the live collider. The extra sample
            // prevents stepping the upright collider into a steep terrain face.
            var leading = Mathf.Min(.5f, Mathf.Max(.1f, Mathf.Min(shape.bounds.extents.x, shape.bounds.extents.z)));
            if (!GroundSample(terrain, start, foot, out var from)
                || !GroundSample(terrain, start + direction * (step * .5f), foot, out var middle)
                || !GroundSample(terrain, start + direction * step, foot, out var to)
                || !GroundSample(terrain, start + direction * (step + leading), foot, out var edge))
                return false;
            if (!LivingRagdollRules.WalkableGround(middle.point.y - from.point.y, step * .5f, from.normal.y, middle.normal.y)
                || !LivingRagdollRules.WalkableGround(to.point.y - middle.point.y, step * .5f, middle.normal.y, to.normal.y)
                || !LivingRagdollRules.WalkableGround(edge.point.y - to.point.y, leading, to.normal.y, edge.normal.y))
                return false;
            // Lift only enough to clear an ascending floor. Gravity and the
            // original character handle descent; do not snap the NPC down.
            lift = Mathf.Max(0, to.point.y - from.point.y, to.point.y - foot + .015f);
            if (lift > LivingRagdollRules.MaxGroundLift) return false;
            // Any vertical adjustment must also clear real obstacles.
            if (lift > .005f)
            {
                foreach (var hit in body.SweepTestAll(Vector3.up, lift + .03f, QueryTriggerInteraction.Ignore))
                    if (hit.collider && !IsWorldTerrain(hit.collider)
                        && !hit.collider.transform.IsChildOf(holder.transform)
                        && !hit.collider.transform.IsChildOf(target.transform)
                        && hit.distance < lift + .015f) return false;
            }
            return true;
        }

        private static bool GroundSample(Collider terrain, Vector3 position, float foot, out RaycastHit result)
        {
            var origin = new Vector3(position.x, foot + .85f, position.z);
            var ray = new Ray(origin, Vector3.down);
            // Prefer a layer-filtered raycast to handle neighbouring heightmap
            // tiles; still require each result to be native terrain.
            var hits = Physics.RaycastAll(ray, 1.7f, 1 << terrain.gameObject.layer, QueryTriggerInteraction.Ignore);
            result = default;
            var nearest = float.PositiveInfinity;
            foreach (var hit in hits)
            {
                if (!IsWorldTerrain(hit.collider) || hit.distance >= nearest) continue;
                result = hit; nearest = hit.distance;
            }
            return result.collider && Mathf.Abs(result.point.y - foot) <= .55f;
        }

        // Stop horizontal travel without ending the knockdown. Gravity, angular
        // motion and the native joints continue to settle the ragdoll.
        private void StopTravel(string reason)
        {
            if (travelStopped) return;
            travelStopped = true;
            network.Log.LogInfo("[LivingRagdoll] travel stopped: " + reason + "; remaining=" + remaining);
        }
        private void ConstrainProxy(Vector3 offset, Vector3 commandedVelocity, float verticalGap = 0f)
        {
            var length = offset.magnitude;
            var correction = LivingRagdollRules.DriftCorrection(length, travelStopped, Profile.Scale);
            var verticalCorrection = Winged ? LivingRagdollRules.WingedVerticalCorrection(verticalGap)
                : Ghost ? LivingRagdollRules.GhostVerticalCorrection(verticalGap) : 0f;
            if (correction > 0 && length > .001f || Mathf.Abs(verticalCorrection) > .001f)
            {
                var shift = (length > .001f ? -offset.normalized * correction : Vector3.zero)
                    + Vector3.up * verticalCorrection;
                // Snapshot ALL positions before moving any parent rigidbody.
                // Apply the same translation to the complete jointed rig.
                for (var i = 0; i < limbs.Length; i++)
                    if (limbs[i]) limbPositions[i] = limbs[i].position;
                for (var i = 0; i < limbs.Length; i++)
                    if (limbs[i] && !limbs[i].isKinematic)
                        limbs[i].position = limbPositions[i] + shift;
                if (Time.realtimeSinceStartup >= nextDriftLog)
                {
                    nextDriftLog = Time.realtimeSinceStartup + .5f;
                    network.Log.LogInfo("[LivingRagdoll] corrected proxy drift=" + length
                        + (Winged || Ghost ? "; verticalGap=" + verticalGap : ""));
                }
            }
            // Sustained pull follows the legal movement of the original NPC.
            // Apply one common velocity change to all limbs; preserve relative
            // joint motion, rotation and vertical velocity rather than steering
            // every individual limb to the same exact velocity.
            var pullCorrection = Vector3.zero;
            if (pull && !travelStopped && commandedVelocity.sqrMagnitude > .001f)
            {
                var anchorVelocity = anchor.linearVelocity; anchorVelocity.y = 0;
                var boundedOffset = Vector3.ClampMagnitude(offset, LivingRagdollRules.SoftVisualOffset * Profile.Scale);
                var desiredVelocity = Vector3.ClampMagnitude(commandedVelocity - boundedOffset * 5f, CreatureForceRules.Speed);
                pullCorrection = Vector3.ClampMagnitude(desiredVelocity - anchorVelocity,
                    LivingRagdollRules.PullAcceleration * Time.fixedDeltaTime);
            }
            // On giant rigs damp shared translation rather than every
            // segment's horizontal velocity, preserving rotational momentum.
            var frostBrake = Vector3.zero;
            if (FrostTroll && travelStopped)
            {
                var shared = Vector3.zero; float mass = 0f;
                foreach (var limb in limbs)
                    if (limb && !limb.isKinematic)
                    { shared += limb.linearVelocity * limb.mass; mass += limb.mass; }
                if (mass > 0f)
                {
                    shared /= mass; shared.y = 0f;
                    frostBrake = shared * Mathf.Clamp01(18f * Time.fixedDeltaTime);
                }
            }
            // Limit runaway drift without freezing rotation or vertical velocity.
            foreach (var limb in limbs)
            {
                if (!limb || limb.isKinematic || !limb.gameObject.activeInHierarchy) continue;
                var velocity = limb.linearVelocity;
                var horizontal = new Vector3(velocity.x, 0, velocity.z);
                if (travelStopped)
                {
                    if (FrostTroll) horizontal = Vector3.ClampMagnitude(horizontal - frostBrake, CreatureForceRules.Speed);
                    else horizontal *= Mathf.Max(0, 1f - 18f * Time.fixedDeltaTime);
                }
                else if (pull) horizontal = Vector3.ClampMagnitude(horizontal + pullCorrection, CreatureForceRules.Speed);
                else
                {
                    var away = length > .001f ? offset / length : Vector3.zero;
                    var outward = Vector3.Dot(horizontal, away);
                    if (outward > 0 && length > LivingRagdollRules.SoftVisualOffset * Profile.Scale)
                        horizontal -= away * outward * Mathf.Clamp01((length - LivingRagdollRules.SoftVisualOffset * Profile.Scale) / (.5f * Profile.Scale));
                    horizontal = Vector3.ClampMagnitude(horizontal, CreatureForceRules.Speed);
                }
                // If the real damage collider cannot follow (terrain or
                // ward), stop the proxy accumulating velocity into the bound.
                var verticalVelocity = velocity.y;
                if ((Winged || Ghost) && Mathf.Abs(verticalCorrection) > .001f && verticalVelocity * verticalGap > 0)
                    verticalVelocity = 0f;
                limb.linearVelocity = horizontal + Vector3.up * verticalVelocity;
            }
        }

        // Immediate, idempotent restoration also runs on death, unload, ownership
        // change, disabled config, joining peer, and plugin world reset.
        private void End(string reason)
        {
            if (finished) return;
            terminationReason = reason;
            var actual = body ? body.position - initialRoot : Vector3.zero; actual.y = 0;
            network?.Log.LogInfo("[LivingRagdoll] ended: " + reason + "; remaining=" + remaining
                + "; actualHorizontal=" + actual.magnitude + "; secondsLeft=" + (deadline - Time.realtimeSinceStartup));
            Finish();
        }
        internal void Finish(string reason = null)
        {
            if (!finished && reason != null) terminationReason = reason;
            Restore();
            if (this) Destroy(this);
        }

        // Every cleanup stage must be attempted, even if a different mod has
        // destroyed an animator, collider, view or renderer in the same frame.
        private void Cleanup(string stage, Action action)
        {
            try { action(); }
            catch (Exception error) { network?.Log.LogWarning("[LivingRagdoll] cleanup "+stage+": "+error.Message); }
        }
        private void Restore()
        {
            if (finished) return;
            finished = true;
            Cleanup("animator", () => recovery?.RestoreAnimator());
            recovery = null;
            Cleanup("gravity", () => { if (restoreFlightGravity && body) body.useGravity = savedGravity; });
            restoreFlightGravity = false;
            var oldHolder = holder;
            holder = null;
            Cleanup("hide proxy", () => { if (oldHolder) oldHolder.SetActive(false); });
            Cleanup("destroy proxy", () => { if (oldHolder) Destroy(oldHolder); });
            foreach (var renderer in hidden)
                Cleanup("renderer", () => { if (renderer) renderer.enabled = true; });
            hidden.Clear();
            if (!ReferenceEquals(interruptedHumanoid, null))
            {
                Cleanup("attack lock", () => LivingRagdollAttackHooks.Unlock(interruptedHumanoid, this));
                interruptedHumanoid = null;
            }
            Cleanup("AI", () => { if (ai && restoreAI && target && !target.IsDead()) ai.enabled = true; });
            restoreAI = false;
            limbs = null; limbPositions = null; recoveryRig = null;
            sendPositions = fromPositions = toPositions = null;
            sendRotations = fromRotations = toRotations = null;
            waterOffsets = null;
            puppet = null; anchor = null; softImpact = null; softSphere = null; softVisual = null;
        }
        private void OnDisable()
        {
            // Merely restoring left a permanently inactive component on a
            // re-enabled NPC, blocking any subsequent TryBegin/Observe.
            Restore();
            if (this) Destroy(this);
        }
        private void OnDestroy() => Restore();
    }
}
