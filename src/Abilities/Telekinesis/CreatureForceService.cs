using System;
using System.Collections;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Concentration;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Skills;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Caster pays locally, as for other sorcery abilities. Server arbitrates both
    // cooldowns; only the current native owner can apply the actual creature effect.
    internal sealed class CreatureForceService
    {
        private readonly TelekinesisNetworkManager network;
        private const float Timeout = 5;
        private readonly Dictionary<ZDOID, float> casters = new Dictionary<ZDOID, float>();
        private readonly Dictionary<ZDOID, float> targets = new Dictionary<ZDOID, float>();
        private readonly Dictionary<string, Permit> permits = new Dictionary<string, Permit>();
        private readonly Dictionary<string, float> completed = new Dictionary<string, float>();
        private readonly Dictionary<string, OwnerReceipt> receipts = new Dictionary<string, OwnerReceipt>();
        private readonly Dictionary<ZDOID, float> localImmunity = new Dictionary<ZDOID, float>();
        private readonly List<CreatureForceMotion> motions = new List<CreatureForceMotion>();
        private readonly List<LivingRagdollService> ragdolls = new List<LivingRagdollService>();
        private Payment payment;
        private float localCooldown;
        private sealed class Payment
        {
            internal string Id;
            internal Player Player;
            internal SkillService Skills;
            internal float Cost, Until;
        }
        private sealed class Permit
        {
            internal long Peer, Owner;
            internal ZDOID Caster, Target;
            internal float Until, CasterUntil, TargetUntil;
            internal bool Pull, RagdollAllowed;
        }
        private sealed class OwnerReceipt { internal bool Applied, Ragdoll; internal float Until; }
        internal LivingRagdollNetwork RagdollNetwork { get; }
        internal CreatureForceService(TelekinesisNetworkManager network)
        { this.network = network; RagdollNetwork = new LivingRagdollNetwork(network); }
        private static float Now => Time.realtimeSinceStartup;
        private static string Key(bool pull) => pull ? SorceryZdoKeys.Telekinesis.PullAvailable : SorceryZdoKeys.Telekinesis.PushAvailable;
        private static string Modifier(bool pull) => pull ? ModifierIds.Pull : ModifierIds.Push;
        private static bool Busy(Dictionary<ZDOID, float> map, ZDOID id) => map.TryGetValue(id, out var until) && until > Now;
        private static bool Mob(Character c) => c && !(c is Player) && c.m_faction != Character.Faction.Boss
            && !CreatureForceRules.TrainingDummy(Utils.GetPrefabName(c.gameObject))
            && !c.IsDead() && !c.IsTamed() && c.GetBaseAI() is MonsterAI;
        private static float Cost(Player player, bool pull, float mass) =>
            CreatureForceRules.Cost(AbilityBalanceRuntime.Get(player, AbilityIds.Telekinesis, Modifier(pull)).Cost, mass);
        private static bool Valid(Player caster, Character target)
        {
            return Mob(target) && QuickThrowCombatTargeting.Legal(caster, target)
                && Vector3.Distance(caster.transform.position, QuickThrowCombatTargeting.Center(target)) <= CreatureForceRules.Range
                && QuickThrowCombatTargeting.VisibleTarget(caster.GetEyePoint(), caster, target, null, out _);
        }
        internal void Publish(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            var zdo = player.GetComponent<ZNetView>().GetZDO();
            bool changed = false;
            foreach (var pull in new[] { false, true })
            {
                bool enabled = network.Config.Enabled.Value && AbilityBalanceRuntime.CreatureForceAvailable(player, Modifier(pull))
                    && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene() && !player.IsSitting();
                if (zdo.GetBool(Key(pull), false) == enabled) continue;
                zdo.Set(Key(pull), enabled); changed = true;
            }
            if (changed) ZDOMan.instance?.ForceSendZDO(zdo.m_uid);
        }
        // True means that a creature-directed gesture has been consumed, even on
        // cooldown or rejection; it must not fall through to Quick Throw.
        internal bool TryCast(Player player, SkillService skills, bool pull)
        {
            if (!AbilityInputState.CanCast(player)) return false;
            if (!network.Ready || !network.Config.Enabled.Value || !AbilityBalanceRuntime.CreatureForceAvailable(player, Modifier(pull))) return false;
            var target = AimTarget(player, out var ray);
            if (!target) return false;
            var validation = CheckTarget(player, target, out var view, out var mass);
            if (!validation.Success) return Fail(player, validation.Failure);
            var cost = Cost(player, pull, mass);
            var pool = ConcentrationService.Current;
            if (pool?.TrySpend(player, cost) != true) return Fail(player, AbilityFailure.InsufficientConcentration);
            var pending = new Payment { Id = Guid.NewGuid().ToString("N"), Player = player, Skills = skills, Cost = cost, Until = Now + Timeout + 1 };
            payment = pending;
            try
            {
                Publish(player);
                network.Send(network.ServerPeer, TelekinesisMessage.CreatureForceRequest, pending.Id, p =>
                { p.Write(view.GetZDO().m_uid); p.Write(pull); p.Write(ray.origin); p.Write(ray.direction); p.Write(mass); }, false);
            }
            catch (Exception error)
            {
                // Dispatch may already have occurred. Do not refund an uncertain cast.
                network.Log.LogWarning("Creature force request: " + error.Message);
            }
            return true;
        }
        private static Character AimTarget(Player player, out Ray ray)
        {
            var camera = Utils.GetMainCamera();
            if (!camera) { ray = default; return null; }
            ray = camera.ViewportPointToRay(new Vector3(.5f, .5f));
            var hits = Physics.RaycastAll(ray.origin, ray.direction, CreatureForceRules.Range + 20,
                Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Water"), QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            Character target = null;
            foreach (var hit in hits)
            {
                var character = hit.collider.GetComponentInParent<Character>();
                if (character == player) continue;
                target = character;
                break;
            }
            return target;
        }

        private AbilityResult CheckTarget(Player player, Character target, out ZNetView view, out float mass)
        {
            view = null;
            mass = 0f;
            if (!Valid(player, target)) return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            var body = target.GetComponent<Rigidbody>();
            if (!body || body.isKinematic || !CreatureForceRules.ValidMass(body.mass)) return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            mass = body.mass;
            view = QuickThrowCombatTargeting.View(target);
            if (payment != null || Now < localCooldown || Busy(localImmunity, view.GetZDO().m_uid))
                return AbilityResult.Failed(AbilityFailure.OnCooldown);
            return AbilityResult.Succeeded();
        }

        internal void PreviewBoth(Player player, out bool push, out bool pull, out bool consumesGesture, out bool consumesPullGesture)
        {
            push = pull = consumesGesture = consumesPullGesture = false;
            if (!network.Ready || !network.Config.Enabled.Value) return;
            var pushEnabled = AbilityBalanceRuntime.CreatureForceAvailable(player, Modifier(false));
            var pullEnabled = AbilityBalanceRuntime.CreatureForceAvailable(player, Modifier(true));
            if (!pushEnabled && !pullEnabled) return;
            var target = AimTarget(player, out _);
            if (!target) return;
            consumesGesture = pushEnabled;
            consumesPullGesture = pullEnabled;
            if (!CheckTarget(player, target, out _, out var mass).Success) return;
            if (pushEnabled) push = ConcentrationService.Current?.CanSpend(player, Cost(player, false, mass)) == true;
            if (pullEnabled) pull = ConcentrationService.Current?.CanSpend(player, Cost(player, true, mass)) == true;
        }

        private static bool Fail(Player player, AbilityFailure failure)
        { AbilityEffectEvents.Failure(player, AbilityIds.Telekinesis, AbilityResult.Failed(failure)); return true; }
        private void Reply(long peer, string id, int status) =>
            network.Send(peer, TelekinesisMessage.CreatureForceResult, id, p => p.Write(status), true);
        internal void Request(long peer, ZDO caster, long playerId, string id, ZPackage packet)
        {
            if (!Guid.TryParseExact(id, "N", out _) || permits.ContainsKey(id) || completed.ContainsKey(id)) return;
            var targetId = packet.ReadZDOID(); var pull = packet.ReadBool();
            var origin = packet.ReadVector3(); var direction = packet.ReadVector3(); var paidMass = packet.ReadSingle();
            var target = ZDOMan.instance.GetZDO(targetId);
            var prefab = target == null ? null : TelekinesisNetworkObject.Prefab(target);
            var character = prefab ? prefab.GetComponent<Character>() : null;
            var live = QuickThrowCombatTargeting.Find(targetId);
            // Verify the mass independently; never authorize travel from an unchecked client value.
            // A dedicated server without a live instance can only verify the registered prefab.
            var body = live ? live.GetComponent<Rigidbody>() : prefab ? prefab.GetComponent<Rigidbody>() : null;
            var player = QuickThrowCombatTargeting.Find(caster.m_uid) as Player;
            var eye = caster.GetPosition() + Vector3.up * 1.6f;
            if (!network.Config.Enabled.Value || !caster.GetBool(Key(pull), false) || targetId == caster.m_uid
                || target == null || !target.IsValid() || target.GetOwner() == 0 || !character
                || character is Player || character.m_faction == Character.Faction.Boss
                || CreatureForceRules.TrainingDummy(prefab.name)
                || !body || (live && body.isKinematic) || !CreatureForceRules.SameMass(paidMass, body.mass)
                || target.GetBool(ZDOVars.s_tamed, false) || !QuickThrowCombatTargeting.HostilePrefab(character, target) && !(live && player && Valid(player, live))
                || !TelekinesisThrowMath.Finite(origin) || !TelekinesisThrowMath.Finite(direction)
                || Vector3.Distance(origin, eye) > 16 || direction.sqrMagnitude < .5f || direction.sqrMagnitude > 1.5f
                || Vector3.Distance(caster.GetPosition(), QuickThrowCombatTargeting.NetworkCenter(target)) > CreatureForceRules.Range
                || !QuickThrowPrediction.InCone(origin, direction, QuickThrowCombatTargeting.NetworkCenter(target), 25, CreatureForceRules.Range + 20)
                || !TelekinesisPermissions.Allowed(playerId, target.GetPosition(), target.GetPosition(), 0, true)
                || live && player && !Valid(player, live)
                || Busy(casters, caster.m_uid) || Busy(targets, targetId) || permits.Count >= 256)
            { completed[id] = Now + 15; Reply(peer, id, 0); return; }
            var nativeLook = caster.GetVec3(ZDOVars.s_lookTarget, Vector3.zero);
            if (nativeLook == Vector3.zero)
            {
                nativeLook = caster.GetRotation() * Vector3.forward; nativeLook.y = 0;
                direction.y = 0;
            }
            else nativeLook -= eye;
            if (nativeLook.sqrMagnitude > .01f && direction.sqrMagnitude > .01f && Vector3.Angle(nativeLook, direction) > 35)
            { completed[id] = Now + 15; Reply(peer, id, 0); return; }
            var permit = new Permit { Peer = peer, Owner = target.GetOwner(), Caster = caster.m_uid, Target = targetId,
                Pull = pull, Until = Now + Timeout, CasterUntil = Now + CreatureForceRules.Cooldown, TargetUntil = Now + CreatureForceRules.TargetImmunity,
                RagdollAllowed = network.Config.ExperimentalLivingRagdoll.Value
                    && RagdollNetwork.CanAuthorize(targetId,LivingRagdollRegistry.Resolve(prefab)) };
            permits.Add(id, permit);
            // Reserve for all players before dispatch, including synchronous host RPCs.
            casters[permit.Caster] = permit.CasterUntil; targets[permit.Target] = permit.TargetUntil;
            network.Send(permit.Owner, TelekinesisMessage.CreatureForceApply, id, p =>
            { p.Write(permit.Caster); p.Write(targetId); p.Write(pull); p.Write(paidMass); p.Write(permit.RagdollAllowed); }, true);
        }
        internal void Apply(string id, ZPackage packet)
        {
            if (!Guid.TryParseExact(id, "N", out _)) return;
            var casterId = packet.ReadZDOID(); var targetId = packet.ReadZDOID(); var pull = packet.ReadBool(); var paidMass = packet.ReadSingle();
            var ragdollAllowed = packet.GetPos() < packet.Size() && packet.ReadBool();
            if (receipts.TryGetValue(id, out var old))
            { network.Send(network.ServerPeer, TelekinesisMessage.CreatureForceReceipt, id, p => { p.Write(old.Applied); p.Write(old.Ragdoll); }, false); return; }
            if (receipts.Count >= 512) return;
            var receipt = new OwnerReceipt { Until = Now + 20 };
            receipts.Add(id, receipt);
            try
            {
                var caster = QuickThrowCombatTargeting.Find(casterId) as Player;
                var target = QuickThrowCombatTargeting.Find(targetId);
                var view = QuickThrowCombatTargeting.View(target);
                if (network.Config.Enabled.Value && caster && target && view && view.IsValid() && view.IsOwner()
                    && !Busy(localImmunity, targetId) && Valid(caster, target))
                {
                    var body = target.GetComponent<Rigidbody>();
                    var delta = target.transform.position - caster.transform.position; delta.y = 0;
                    // Runtime mass can change between payment and execution. Reject rather
                    // than charging for a different creature state; receipt refunds the payer.
                    var distance = body && !body.isKinematic && CreatureForceRules.SameMass(paidMass, body.mass)
                        ? CreatureForceRules.Distance(pull, paidMass) : 0;
                    if (distance > 0 && delta.sqrMagnitude > .001f)
                    {
                        // Native parry eligibility, with no HitData or artificial damage.
                        if (target.m_staggerWhenBlocked && target.m_staggerDamageFactor > 0)
                        {
                            var alreadyStaggered = target.IsStaggering();
                            target.Stagger(delta.normalized);
                            if (!alreadyStaggered)
                                network.StartCoroutine(ConfirmStaggerFeedback(id, target, view));
                        }
                        localImmunity[targetId] = Now + CreatureForceRules.TargetImmunity;
                        receipt.Applied = true;
                        var travel = pull ? CreatureForceRules.PullTravel(delta.magnitude, distance) : distance;
                        if (travel > .01f && ragdollAllowed && LivingRagdollService.TryBegin(target, caster, body, pull, travel,
                            delta.normalized, network, id, out var ragdoll))
                        {
                            ragdolls.Add(ragdoll); receipt.Ragdoll = true;
                            RagdollNetwork.TrackOwner(id, ragdoll);
                        }
                        else if (travel > .01f)
                        {
                            network.Log.LogInfo("[LivingRagdoll] using original creature motion for " + target.gameObject.name);
                            var motion = target.gameObject.AddComponent<CreatureForceMotion>();
                            motion.Begin(target, caster, body, pull, travel, delta.normalized);
                            motions.Add(motion);
                        }
                    }
                }
            }
            catch (Exception error) { network.Log.LogWarning("Creature force apply: " + error.Message); }
            network.Send(network.ServerPeer, TelekinesisMessage.CreatureForceReceipt, id, p => { p.Write(receipt.Applied); p.Write(receipt.Ragdoll); }, false);
        }
        // Stagger() dispatches the native animation RPC; its animation state may
        // not change until the following frame. Only play native critical feedback
        // for a newly confirmed stagger, once, on the current creature owner.
        private IEnumerator ConfirmStaggerFeedback(string id, Character target, ZNetView view)
        {
            var deadline = Now + .5f;
            while (Now < deadline && receipts.ContainsKey(id) && target && view && view.IsValid()
                && view.IsOwner() && !target.IsDead())
            {
                if (target.IsStaggering())
                {
                    try
                    {
                        target.m_critHitEffects?.Create(target.GetCenterPoint(), Quaternion.identity,
                            target.transform, 1f, -1, target.GetZDOID());
                    }
                    catch (Exception error) { network.Log.LogWarning("Creature force stagger feedback: " + error.Message); }
                    yield break;
                }
                yield return null;
            }
        }
        internal void Receipt(long peer, string id, bool applied, bool ragdoll)
        {
            if (!permits.TryGetValue(id, out var permit) || peer != permit.Owner) return;
            permits.Remove(id); completed[id] = Now + 15;
            if (!applied)
            {
                if (casters.TryGetValue(permit.Caster, out var c) && c == permit.CasterUntil) casters.Remove(permit.Caster);
                if (targets.TryGetValue(permit.Target, out var t) && t == permit.TargetUntil) targets.Remove(permit.Target);
                Reply(permit.Peer, id, 0); return;
            }
            // The full immunity starts at confirmation, not at initial packet send.
            casters[permit.Caster] = Math.Max(permit.CasterUntil, Now + CreatureForceRules.Cooldown);
            targets[permit.Target] = Math.Max(permit.TargetUntil, Now + CreatureForceRules.TargetImmunity);
            if (ragdoll && permit.RagdollAllowed)
                RagdollNetwork.Authorize(id, permit.Target, permit.Owner);
            Reply(permit.Peer, id, 1);
            var source = ZDOMan.instance.GetZDO(permit.Caster); var target = ZDOMan.instance.GetZDO(permit.Target);
            if (source != null && target != null)
            {
                var a = source.GetPosition() + Vector3.up; var b = target.GetPosition() + Vector3.up;
                network.Send(ZRoutedRpc.Everybody, TelekinesisMessage.CreatureForceVfx, id, p =>
                { p.Write(permit.Pull ? b : a); p.Write(permit.Pull ? a - b : b - a); p.Write(permit.Pull); }, true);
            }
        }
        internal void Result(string id, int status)
        {
            if (payment == null || payment.Id != id) return;
            var pending = payment; payment = null;
            if (!PlayerAuthority.IsLocalOwner(pending.Player)) return;
            if (status == 0)
            { ConcentrationService.Current?.Refund(pending.Player, pending.Cost); Fail(pending.Player, AbilityFailure.Rejected); }
            else
            {
                localCooldown = Now + CreatureForceRules.Cooldown;
                if (status == 1) pending.Skills.AddExperience(pending.Player, AbilityIds.Telekinesis, 1);
                else network.Log.LogWarning("Creature force result unknown; expenditure retained to prevent a duplicate/free cast.");
            }
        }
        internal void Visual(string id, ZPackage packet)
        {
            var position = packet.ReadVector3(); var direction = packet.ReadVector3();
            // The optional trailing flag preserves the original two-vector packet layout.
            var pull = packet.GetPos() < packet.Size() && packet.ReadBool();
            if (!Guid.TryParseExact(id, "N", out var operation)) return;
            var message = new ShockwaveEvent(operation, position, direction,
                pull ? ShockwaveAction.CreaturePull : ShockwaveAction.CreaturePush);
            if (!ShockwaveState.Valid(message)) return;
            TelekinesisShockwaveVfx.Current?.Play(message);
            SorceryEffectSystem.Current?.PlayCreatureForce(message);
        }
        internal void Tick()
        {
            if (payment != null && Now >= payment.Until) Result(payment.Id, 2);
            foreach (var pair in new List<KeyValuePair<string, Permit>>(permits))
                if (Now >= pair.Value.Until)
                {
                    permits.Remove(pair.Key); completed[pair.Key] = Now + 15;
                    Reply(pair.Value.Peer, pair.Key, 2);
                }
            Expire(casters); Expire(targets); Expire(localImmunity); Expire(completed);
            foreach (var pair in new List<KeyValuePair<string, OwnerReceipt>>(receipts))
                if (Now >= pair.Value.Until) receipts.Remove(pair.Key);
            motions.RemoveAll(motion => !motion);
            ragdolls.RemoveAll(ragdoll => !ragdoll);
            RagdollNetwork.Tick();
        }
        private static void Expire<T>(Dictionary<T, float> map)
        { foreach (var pair in new List<KeyValuePair<T, float>>(map)) if (Now >= pair.Value) map.Remove(pair.Key); }
        internal void Clear()
        {
            foreach (var motion in motions) if (motion) UnityEngine.Object.Destroy(motion);
            motions.Clear();
            RagdollNetwork.Clear();
            foreach (var ragdoll in ragdolls) if (ragdoll) ragdoll.Finish();
            ragdolls.Clear(); payment = null; localCooldown = 0;
            casters.Clear(); targets.Clear(); permits.Clear(); completed.Clear(); receipts.Clear(); localImmunity.Clear();
        }
    }
}
