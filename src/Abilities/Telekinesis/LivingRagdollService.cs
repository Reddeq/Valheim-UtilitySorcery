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
        private bool restoreAI, pull, finished, started;
        private float deadline, remaining;
        private Vector3 anchorOffset;

        private static bool Solo(TelekinesisNetworkManager network) =>
            network && network.Config.Enabled.Value && ZNet.instance && Player.m_localPlayer
            && LivingRagdollRules.CanRun(network.Config.ExperimentalLivingRagdoll.Value,
                ZNet.instance.IsServer(), ZNet.instance.IsDedicated(), ZNet.instance.GetPeers().Count);

        internal static bool TryBegin(Character target, Player caster, Rigidbody body, bool pull, float travel,
            Vector3 direction, TelekinesisNetworkManager network, out LivingRagdollService effect)
        {
            effect = null;
            LivingRagdollService candidate = null;
            try
            {
                if (!Solo(network) || !target || !caster || caster != Player.m_localPlayer || !body
                    || body.isKinematic || travel <= .01f || !ZNetScene.instance
                    || target.GetComponent<LivingRagdollService>()) return false;
                var view = QuickThrowCombatTargeting.View(target);
                if (!view || !view.IsValid() || !view.IsOwner()) return false;
                var original = TelekinesisNetworkObject.Prefab(view.GetZDO());
                var name = original ? LivingRagdollRules.Prefab(original.name) : null;
                if (name == null) return false;
                var prefab = ZNetScene.instance.GetPrefab(name);
                if (!prefab || !prefab.GetComponent<Ragdoll>()) return false;
                candidate = target.gameObject.AddComponent<LivingRagdollService>();
                candidate.target = target; candidate.caster = caster; candidate.body = body;
                candidate.view = view; candidate.network = network; candidate.pull = pull;
                candidate.remaining = travel;
                if (!candidate.Prepare(prefab, direction, travel))
                { candidate.Finish(); return false; }
                effect = candidate;
                return true;
            }
            catch (Exception error)
            {
                if (candidate) candidate.Finish();
                network?.Log.LogWarning("Living ragdoll unavailable; using normal force: " + error.Message);
                return false;
            }
        }

        private bool Prepare(GameObject prefab, Vector3 direction, float travel)
        {
            ai = target.GetBaseAI() as MonsterAI;
            if (!ai || !ai.enabled) return false;
            // Clone under an inactive parent so Ragdoll.Awake/ZNetView.Awake cannot
            // register a corpse or schedule loot. Remove scripts before activation.
            holder = new GameObject("UtilitySorcery_LivingRagdoll");
            holder.SetActive(false);
            puppet = Instantiate(prefab, target.transform.position, target.transform.rotation, holder.transform);
            puppet.SetActive(false);
            foreach (var script in puppet.GetComponentsInChildren<MonoBehaviour>(true))
                if (script && !(script is ZNetView)) DestroyImmediate(script);
            foreach (var script in puppet.GetComponentsInChildren<ZNetView>(true))
                if (script) DestroyImmediate(script);
            if (puppet.GetComponentsInChildren<MonoBehaviour>(true).Length != 0) return false;
            foreach (var animator in puppet.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            foreach (var source in puppet.GetComponentsInChildren<AudioSource>(true)) source.enabled = false;
            foreach (var particles in puppet.GetComponentsInChildren<ParticleSystem>(true))
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            limbs = puppet.GetComponentsInChildren<Rigidbody>(true);
            if (limbs.Length < 3 || limbs.Length > 40 || puppet.GetComponentsInChildren<Joint>(true).Length < 2)
                return false;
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
            if (!anchor) return false;
            anchorOffset = anchor.transform.position - body.position;
            if (!TelekinesisThrowMath.Finite(anchorOffset) || anchorOffset.sqrMagnitude > 16) return false;

            // Preserve the live NPC's damage collider. Cosmetic limbs interact with
            // terrain, not their own hidden character or the player.
            var liveColliders = target.GetComponentsInChildren<Collider>(true);
            var playerColliders = caster.GetComponentsInChildren<Collider>(true);
            var proxyColliders = puppet.GetComponentsInChildren<Collider>(true);
            if (proxyColliders.Length == 0) return false;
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
            foreach (var limb in limbs)
            {
                if (!limb.gameObject.activeInHierarchy) continue;
                limb.isKinematic = false; limb.useGravity = true;
                limb.linearVelocity = velocity;
            }
            anchor.angularVelocity = Vector3.Cross(Vector3.up, velocity.normalized) * 3f;

            // Do not disable Character, its animator or network view. Native damage,
            // stagger and death continue on the original. Only AI and rendering are suspended.
            restoreAI = ai.enabled; ai.enabled = false;
            foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
                if (renderer.enabled) { hidden.Add(renderer); renderer.enabled = false; }
            var liveVelocity = body.linearVelocity;
            body.linearVelocity = new Vector3(0, liveVelocity.y, 0);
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
                    || caster.IsDead() || !BaseAI.IsEnemy(target, caster) || Time.realtimeSinceStartup >= deadline)
                { Finish(); return; }
                // Follow the physical torso with the original upright hit collider,
                // using its native sweep, total travel allowance and ward permissions.
                var desired = anchor.position - anchorOffset - body.position;
                desired.y = 0;
                if (!TelekinesisThrowMath.Finite(desired)
                    || desired.sqrMagnitude > LivingRagdollRules.MaxVisualOffset * LivingRagdollRules.MaxVisualOffset)
                { Finish(); return; }
                var velocity = body.linearVelocity;
                body.linearVelocity = new Vector3(0, velocity.y, 0);
                var allowance = remaining;
                if (pull)
                {
                    var toward = caster.transform.position - body.position; toward.y = 0;
                    allowance = CreatureForceRules.PullTravel(toward.magnitude, remaining);
                    if (toward.sqrMagnitude > .001f && Vector3.Dot(desired, toward) <= 0) allowance = 0;
                }
                var step = Mathf.Min(allowance, desired.magnitude, CreatureForceRules.Speed * Time.fixedDeltaTime);
                if (step <= .005f)
                {
                    if (desired.magnitude > .35f) Finish();
                    return;
                }
                var direction = desired.normalized;
                if (body.SweepTest(direction, out var hit, step + .03f, QueryTriggerInteraction.Ignore))
                    step = Mathf.Max(0, hit.distance - .03f);
                var start = body.position; var end = start + direction * step;
                var radius = target.GetCollider() ? target.GetCollider().bounds.extents.x : .3f;
                if (step <= .005f || !TelekinesisPermissions.Allowed(caster.GetPlayerID(), start, end, radius, true))
                { Finish(); return; }
                // A pull must not cross the minimum separation, even if the proxy rolls sideways.
                if (pull)
                {
                    var offset = end - caster.transform.position; offset.y = 0;
                    if (offset.magnitude < CreatureForceRules.MinimumPullDistance) { Finish(); return; }
                }
                body.MovePosition(end);
                remaining -= step;
            }
            catch (Exception error)
            { network?.Log.LogWarning("Living ragdoll recovery: " + error.Message); Finish(); }
        }

        // Immediate, idempotent restoration also runs on death, unload, ownership
        // change, disabled config, joining peer, and plugin world reset.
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
