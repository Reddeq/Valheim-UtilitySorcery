using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Experimental local-only physical proxy. The original character remains the sole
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
        private float deadline, remaining;
        private Vector3 anchorOffset;
        private Vector3[] limbPositions;
        private float nextDriftLog;
        private bool loggedGroundContact;
        private Vector3 initialRoot;

        private static int RemotePeers()
        {
            var count = 0;
            foreach (var peer in ZNet.instance.GetPeers())
                if (peer != null && peer.m_uid != ZNet.GetUID()) count++;
            return count;
        }
        private static bool Solo(TelekinesisNetworkManager network) =>
            network && network.Config.Enabled.Value && ZNet.instance && Player.m_localPlayer
            && LivingRagdollRules.CanRun(network.Config.ExperimentalLivingRagdoll.Value,
                ZNet.instance.IsServer(), ZNet.instance.IsDedicated(), RemotePeers());
        private static bool Reject(TelekinesisNetworkManager network, string reason)
        {
            network?.Log.LogInfo("[LivingRagdoll] fallback: " + reason);
            return false;
        }
        private static string CleanName(string name) =>
            name != null && name.EndsWith("(Clone)", StringComparison.Ordinal)
                ? name.Substring(0, name.Length - "(Clone)".Length).TrimEnd() : name;

        internal static bool TryBegin(Character target, Player caster, Rigidbody body, bool pull, float travel,
            Vector3 direction, TelekinesisNetworkManager network, out LivingRagdollService effect)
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
                var name = LivingRagdollRules.Prefab(originalName);
                if (name == null) return Reject(network, "unsupported prefab=" + originalName);
                if (!Solo(network)) return Reject(network, "world gate: enabled=" + network.Config.ExperimentalLivingRagdoll.Value
                    + "; server=" + ZNet.instance.IsServer() + "; dedicated=" + ZNet.instance.IsDedicated()
                    + "; remotePeers=" + RemotePeers() + "; localPlayer=" + (bool)Player.m_localPlayer);
                if (caster != Player.m_localPlayer || body.isKinematic || travel <= .01f || target.GetComponent<LivingRagdollService>())
                    return Reject(network, "caster/body/travel/busy gate; travel=" + travel);
                var prefab = ZNetScene.instance.GetPrefab(name);
                if (!prefab) return Reject(network, "missing ragdoll prefab=" + name);
                if (!prefab.GetComponentInChildren<Ragdoll>(true)) return Reject(network, "missing Ragdoll component=" + name);
                network.Log.LogInfo("[LivingRagdoll] preparing " + originalName + " -> " + prefab.name + "; travel=" + travel);
                candidate = target.gameObject.AddComponent<LivingRagdollService>();
                candidate.target = target; candidate.caster = caster; candidate.body = body;
                candidate.view = view; candidate.network = network; candidate.pull = pull;
                candidate.remaining = travel;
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
            // Clone under an inactive parent so Ragdoll.Awake/ZNetView.Awake cannot
            // register a corpse or schedule loot. Remove scripts before activation.
            holder = new GameObject("UtilitySorcery_LivingRagdoll");
            holder.SetActive(false);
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
            if (limbs.Length < 3 || limbs.Length > 40 || joints < 2)
                return Reject(network, "invalid physics rig; bodies=" + limbs.Length + "; joints=" + joints);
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
            if (!anchor) return Reject(network, "missing torso anchor");
            anchorOffset = anchor.transform.position - body.position;
            if (!TelekinesisThrowMath.Finite(anchorOffset) || anchorOffset.sqrMagnitude > 16)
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
            var velocity = (pull ? -direction : direction) * LivingRagdollRules.LaunchSpeed(travel) + Vector3.up * 1.25f;
            int activeBodies = 0;
            foreach (var limb in limbs)
            {
                if (!limb.gameObject.activeInHierarchy) continue;
                limb.isKinematic = false; limb.useGravity = true;
                limb.linearVelocity = velocity; activeBodies++;
            }
            if (!anchor.gameObject.activeInHierarchy || activeBodies < 3)
                return Reject(network, "inactive physics rig; active bodies=" + activeBodies);
            // Refresh physics poses after moving inactive bones and enabling the clone.
            Physics.SyncTransforms();
            anchor.angularVelocity = Vector3.Cross(Vector3.up, velocity.normalized) * 3f;

            // Do not disable Character, its animator or network view. Native damage,
            // stagger and death continue on the original. Only AI and rendering are suspended.
            restoreAI = ai.enabled; ai.enabled = false;
            foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
                if (renderer.enabled) { hidden.Add(renderer); renderer.enabled = false; }
            var liveVelocity = body.linearVelocity;
            body.linearVelocity = new Vector3(0, liveVelocity.y, 0);
            initialRoot = body.position;
            deadline = Time.realtimeSinceStartup + LivingRagdollRules.Duration;
            started = true;
            return true;
        }

        private void FixedUpdate()
        {
            if (!started || finished) return;
            try
            {
                if (!Solo(network) || !target || !caster || !body || body.isKinematic || !anchor
                    || !view || !view.IsValid() || !view.IsOwner() || target.IsDead() || target.IsTamed()
                    || caster.IsDead() || !BaseAI.IsEnemy(target, caster))
                { End("world/owner/target gate"); return; }
                if (Time.realtimeSinceStartup >= deadline) { End("knockdown complete"); return; }
                // The live NPC is the authority for collision/ward permissions. A
                // visual proxy drifting faster than its collider is NOT a reason to
                // restore animation. Keep the rig near the last legal root instead.
                var desired = anchor.position - anchorOffset - body.position;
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
                ConstrainProxy(desired, commandedVelocity);
            }
            catch (Exception error)
            { network?.Log.LogWarning("Living ragdoll recovery: " + error.Message); Finish(); }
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
        private void ConstrainProxy(Vector3 offset, Vector3 commandedVelocity)
        {
            var length = offset.magnitude;
            var correction = LivingRagdollRules.DriftCorrection(length, travelStopped);
            if (correction > 0 && length > .001f)
            {
                var shift = -offset.normalized * correction;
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
                    network.Log.LogInfo("[LivingRagdoll] corrected proxy drift=" + length);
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
                var boundedOffset = Vector3.ClampMagnitude(offset, LivingRagdollRules.SoftVisualOffset);
                var desiredVelocity = Vector3.ClampMagnitude(commandedVelocity - boundedOffset * 5f, CreatureForceRules.Speed);
                pullCorrection = Vector3.ClampMagnitude(desiredVelocity - anchorVelocity,
                    LivingRagdollRules.PullAcceleration * Time.fixedDeltaTime);
            }
            // Limit runaway drift without freezing rotation or vertical velocity.
            foreach (var limb in limbs)
            {
                if (!limb || limb.isKinematic || !limb.gameObject.activeInHierarchy) continue;
                var velocity = limb.linearVelocity;
                var horizontal = new Vector3(velocity.x, 0, velocity.z);
                if (travelStopped) horizontal *= Mathf.Max(0, 1f - 18f * Time.fixedDeltaTime);
                else if (pull) horizontal = Vector3.ClampMagnitude(horizontal + pullCorrection, CreatureForceRules.Speed);
                else
                {
                    var away = length > .001f ? offset / length : Vector3.zero;
                    var outward = Vector3.Dot(horizontal, away);
                    if (outward > 0 && length > LivingRagdollRules.SoftVisualOffset)
                        horizontal -= away * outward * Mathf.Clamp01((length - LivingRagdollRules.SoftVisualOffset) / .5f);
                    horizontal = Vector3.ClampMagnitude(horizontal, CreatureForceRules.Speed);
                }
                limb.linearVelocity = horizontal + Vector3.up * velocity.y;
            }
        }

        // Immediate, idempotent restoration also runs on death, unload, ownership
        // change, disabled config, joining peer, and plugin world reset.
        private void End(string reason)
        {
            var actual = body ? body.position - initialRoot : Vector3.zero; actual.y = 0;
            network?.Log.LogInfo("[LivingRagdoll] ended: " + reason + "; remaining=" + remaining
                + "; actualHorizontal=" + actual.magnitude + "; secondsLeft=" + (deadline - Time.realtimeSinceStartup));
            Finish();
        }
        internal void Finish()
        {
            Restore();
            Destroy(this);
        }
        private void Restore()
        {
            if (finished) return;
            finished = true;
            if (holder) { holder.SetActive(false); Destroy(holder); holder = null; }
            foreach (var renderer in hidden) if (renderer) renderer.enabled = true;
            hidden.Clear();
            if (ai && restoreAI && target && !target.IsDead()) ai.enabled = true;
        }
        private void OnDisable() => Restore();
        private void OnDestroy() => Restore();
    }
}
