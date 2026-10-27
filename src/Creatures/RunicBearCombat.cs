using ReddeqsUtilitySorcery.Core;
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Creatures
{
    internal sealed class RunicBearCombat : MonoBehaviour
    {
        internal static readonly HashSet<RunicBearCombat> Instances = new HashSet<RunicBearCombat>();
        internal static readonly Dictionary<MonsterAI, RunicBearCombat> Controllers = new Dictionary<MonsterAI, RunicBearCombat>();
        private static readonly int Geometry = LayerMask.GetMask("terrain", "static_solid", "piece", "Default", "vehicle");
        private static readonly int Collision = Geometry | LayerMask.GetMask("character", "character_net", "character_ghost", "hitbox");
        private readonly RaycastHit[] hits = new RaycastHit[64];
        private readonly Collider[] overlaps = new Collider[32];
        private Character bear;
        private MonsterAI ai;
        private Humanoid humanoid;
        private ItemDrop.ItemData slam;
        private ZNetView view;
        private StoneRingState ring;
        private long lastOwner;
        private long seenId;
        private long presentedCast;
        private int seenRevision = -1;
        private long observedSerial;
        private float nextStateRead;
        private float nextBindingCheck;
        private float nextCheck;
        private double lastFlight;
        private double minimumLaunch, slamDeadline;
        private bool awaitingSlam, slamStarted;
        private float nextSlamAttempt;
        private bool shutdown, initialized, readyLogged, launchLogged;
        internal bool Holding => !shutdown && ring != null && ring.Phase != 0 && view && view.IsValid() && ring.Owner == view.GetZDO().GetOwner();
        internal bool BindingActive(long cast, long owner = 0) => Holding && isActiveAndEnabled && bear && !bear.IsDead()
            && ring.Id == cast && (owner == 0 || ring.Owner == owner);
        internal static double Now => ZNet.instance ? ZNet.instance.GetTime().Ticks / (double)TimeSpan.TicksPerSecond : 0;

        private void Awake()
        {
            view = GetComponent<ZNetView>(); bear = GetComponent<Character>(); ai = GetComponent<MonsterAI>();
            humanoid = GetComponent<Humanoid>();
            if (!view || !view.IsValid()) return;
            Instances.Add(this); bear.m_onDeath += Died;
            Controllers[ai] = this;
            view.Register<ZPackage>(SorceryRpcIds.RunicBear.RingState, Receive);
            view.Register<long, ZDOID>(SorceryRpcIds.RunicBear.RingAck, Ack);
        }
        private void Start()
        {
            if (!view || !view.IsValid()) return;
            lastOwner = view.GetZDO().GetOwner(); initialized = true;
            var bytes = view.GetZDO().GetByteArray(SorceryZdoKeys.RunicBear.RingState, null);
            if (bytes == null || bytes.Length == 0) return;
            if (view.IsOwner())
            {
                // Unloading/saving never resumes an unfinished damaging volley.
                view.GetZDO().Set(SorceryZdoKeys.RunicBear.RingState, Array.Empty<byte>());
                SetCooldown(Now + RunicBearContent.Current.Config.Cooldown.Value);
            }
            else Receive(lastOwner, new ZPackage(bytes));
        }
        private void FixedUpdate()
        {
            var content = RunicBearContent.Current;
            if (shutdown || !initialized || content == null || !view || !view.IsValid()) return;
            var owner = view.GetZDO().GetOwner();
            if (owner != lastOwner)
            {
                TelekineticBindings.Release(this);
                presentedCast = 0;
                ring = null; GetComponent<RunicBearPresentation>()?.ClearRing(); lastOwner = owner;
                seenId = 0; seenRevision = -1;
                awaitingSlam = false;
                if (view.IsOwner()) { view.GetZDO().Set(SorceryZdoKeys.RunicBear.RingState, Array.Empty<byte>()); SetCooldown(Now + content.Config.Cooldown.Value); }
            }
            if (!view.IsOwner())
            {
                // A client may load the bear after the reliable begin RPC was delivered.
                // Recover from its ZDO without resending starts or allocating every frame.
                if (Time.time >= nextStateRead)
                {
                    nextStateRead = Time.time + 0.25f;
                    var serial = view.GetZDO().GetLong(SorceryZdoKeys.RunicBear.RingSerial, 0);
                    if (serial != observedSerial)
                    {
                        observedSerial = serial;
                        var bytes = view.GetZDO().GetByteArray(SorceryZdoKeys.RunicBear.RingState, null);
                        if (bytes != null && bytes.Length > 0) Receive(owner, new ZPackage(bytes));
                        else { ring = null; TelekineticBindings.Release(this); GetComponent<RunicBearPresentation>()?.ClearRing(); }
                    }
                }
                if (Time.time >= nextBindingCheck) { nextBindingCheck = Time.time + 0.25f; UpdateBindings(); }
                return;
            }
            if (bear.IsDead()) { Cancel("death"); return; }
            if (ring != null && ring.Phase != 0)
            {
                if (!content.Config.StoneRingEnabled.Value || bear.IsStaggering() || !isActiveAndEnabled) { Cancel("disabled/stagger"); return; }
                ai.StopMoving(); bear.SetMoveDir(Vector3.zero); bear.SetVelocity(Vector3.zero);
                var targetZdo = ZDOMan.instance.GetZDO(ring.Target);
                var targetObject = ZNetScene.instance.FindInstance(ring.Target);
                if (targetZdo == null || !targetObject || targetZdo.GetBool(ZDOVars.s_dead, false) || !PeerPresent(targetZdo.GetOwner())) { Cancel("target disconnected/dead/unloaded"); return; }
                if (ring.Phase == 1)
                {
                    // A normal hit can briefly make native StartAttack refuse a cast. Retry
                    // the windup rather than cancelling the ring because of ordinary damage.
                    if (awaitingSlam && !slamStarted && Time.time >= nextSlamAttempt)
                    {
                        nextSlamAttempt = Time.time + 0.1f;
                        slamStarted = StartSlam(targetObject.GetComponent<Character>());
                    }
                    if (awaitingSlam ? Now > slamDeadline : Now - ring.Began > 5)
                        Cancel(awaitingSlam ? "native slam impact timeout" : "telegraph acknowledgement timeout");
                    return;
                }
                if (Now < ring.Launch) return;
                Fly(); return;
            }
            if (Time.time < nextCheck) return; nextCheck = Time.time + 0.25f;
            if (!content.Config.StoneRingEnabled.Value || !content.Config.ValidAttack || ai.IsSleeping() || !ai.IsAlerted()
                || bear.InAttack() || bear.IsStaggering() || bear.IsTeleporting()) return;
            var ready = view.GetZDO().GetLong(SorceryZdoKeys.RunicBear.Cooldown, 0) / (double)TimeSpan.TicksPerSecond;
            if (Now < ready) return;
            if (!readyLogged && ready > 0) { content.Trace("cooldown ready " + view.GetZDO().m_uid); readyLogged = true; }
            var target = ai.GetTargetCreature() as Player;
            if (!target || target.IsDead() || target.IsTeleporting() || !ai.CanSenseTarget(target)) return;
            var distance = Vector3.Distance(bear.transform.position, target.transform.position);
            if (distance < content.Config.MinDistance.Value || distance > content.Config.MaxDistance.Value) return;
            Begin(target, distance);
        }
        private bool PeerPresent(long peer) => peer == ZNet.GetUID() || ZNet.instance.GetPeer(peer) != null
            || !ZNet.instance.IsServer() && ZNet.instance.GetServerPeer() != null; // clients route other peer RPCs through the server

        private void Begin(Player target, float distance)
        {
            var c = RunicBearContent.Current.Config;
            var targetView = target.GetComponent<ZNetView>(); if (!targetView || !targetView.IsValid()) return;
            var center = target.GetCenterPoint();
            var positions = new List<Vector3>(); var rotation = UnityEngine.Random.Range(0f, 360f);
            for (var i = 0; i < c.Count.Value; i++)
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var candidate = StoneRingRules.Candidate(center, i, c.Count.Value, c.Radius.Value * (1 - attempt * 0.15f), rotation);
                candidate.y += UnityEngine.Random.Range(-0.15f, 0.15f) + attempt * 0.25f;
                if (!ZNetScene.instance.IsAreaReady(candidate) || Physics.CheckSphere(candidate, StoneRingRules.StoneRadius, Geometry, QueryTriggerInteraction.Ignore)
                    || Physics.Linecast(center, candidate, Geometry, QueryTriggerInteraction.Ignore)) continue;
                positions.Add(candidate); break;
            }
            if (positions.Count == 0) { SetCooldown(Now + c.Cooldown.Value); RunicBearContent.Current.Trace("cancel: no stone clearance"); return; }
            ring = new StoneRingState { Id = ZNet.instance.GetTime().Ticks, Owner = ZNet.GetUID(), Target = targetView.GetZDO().m_uid,
                Phase = 1, Center = center, Starts = positions.ToArray(), Ends = new Vector3[positions.Count], Speed = c.Speed.Value, Damage = c.Damage.Value,
                CastTime = c.CastTime.Value, Lifetime = c.MaxFlightTime.Value, Began = Now,
                SlowPercent = c.SlowEnabled.Value && RunicBearConfig.Finite(c.SlowPercent.Value) ? c.SlowPercent.Value : 0,
                SlowVfx = c.SlowVFXEnabled.Value };
            launchLogged = false;
            awaitingSlam = false;
            ai.StopMoving(); bear.SetMoveDir(Vector3.zero); bear.SetVelocity(Vector3.zero);
            RunicBearContent.Current.Trace($"start={ring.Id} target={ring.Target} distance={distance:F1} center={center} stones={positions.Count}");
            Publish();
        }
        private void Ack(long sender, long id, ZDOID playerId)
        {
            if (shutdown || !view || !view.IsValid() || !view.IsOwner() || ring == null || ring.Phase == 0 || ring.Id != id) return;
            var player = ZDOMan.instance.GetZDO(playerId);
            var instance = ZNetScene.instance.FindInstance(playerId);
            if (player == null || player.GetOwner() != sender || !instance || !instance.GetComponent<Player>()
                || Vector3.Distance(player.GetPosition(), ring.Center) > 35 || !ring.Acknowledge(playerId, Now)) return;
            if (ring.Phase != 1 || ring.Target != playerId || Now - ring.Began > 5) return;
            // Start the actual native attack only after the target has seen the stones.
            // Its animation event releases them, with the full warning interval as a lower bound.
            minimumLaunch = Now + ring.CastTime; slamDeadline = Now + Math.Max(6, ring.CastTime + 2);
            awaitingSlam = true; slamStarted = false; nextSlamAttempt = Time.time;
        }
        private bool StartSlam(Character target)
        {
            if (!humanoid || !target || target.IsDead() || bear.IsDead() || bear.IsStaggering() || bear.InAttack()) return false;
            if (slam == null)
                foreach (var item in humanoid.GetInventory().GetAllItems())
                    if (item.m_dropPrefab && item.m_dropPrefab.name == RunicBearIds.Slam) { slam = item; break; }
            if (slam == null || humanoid.GetCurrentWeapon() != slam && !humanoid.EquipItem(slam, false)) return false;
            var direction = target.transform.position - transform.position; direction.y = 0;
            if (direction.sqrMagnitude > 0.01f) bear.SetLookDir(direction.normalized, 0);
            return humanoid.StartAttack(target, false);
        }
        internal void SlamImpact()
        {
            if (!Holding || !view.IsOwner() || !awaitingSlam || !slamStarted || ring.Phase != 1 || bear.IsDead() || bear.IsStaggering()) return;
            awaitingSlam = false;
            if (!ring.LaunchAfterImpact(Now, minimumLaunch)) return;
            lastFlight = ring.Launch;
            RunicBearContent.Current.Trace("native slam impact; launch scheduled " + ring.Id + " at " + ring.Launch);
            Publish();
        }
        private void Publish()
        {
            ring.Revision++;
            var packet = ring.Encode(); view.GetZDO().Set(SorceryZdoKeys.RunicBear.RingState, packet.GetArray());
            view.GetZDO().Set(SorceryZdoKeys.RunicBear.RingSerial, ring.Id + ring.Revision);
            try { presentedCast = GetComponent<RunicBearPresentation>()?.Show(ring) == true ? ring.Id : 0; }
            catch (Exception error)
            {
                presentedCast = 0; TelekineticBindings.Release(this);
                RunicBearContent.Current.Log.LogWarning("Runic Bear presentation failed: " + error);
                if (ring.Phase != 0) Cancel("stone presentation failed");
                return;
            }
            UpdateBindings();
            view.InvokeRPC(ZNetView.Everybody, SorceryRpcIds.RunicBear.RingState, packet);
        }
        private void Receive(long sender, ZPackage packet)
        {
            if (shutdown || !view || !view.IsValid() || sender != view.GetZDO().GetOwner()) return;
            try
            {
                var incoming = StoneRingState.Decode(packet);
                if (incoming.Owner != sender || Now - incoming.Began > StoneRingRules.MaxPresentationAge || incoming.Began > Now + 2
                    || incoming.Id < seenId || incoming.Id == seenId && incoming.Revision <= seenRevision) return;
                seenId = incoming.Id; seenRevision = incoming.Revision;
                if (!view.IsOwner())
                {
                    if (ring != null && (ring.Id != incoming.Id || ring.Target != incoming.Target || ring.Owner != incoming.Owner)) TelekineticBindings.Release(this);
                    ring = incoming;
                }
                if (ring == null || ring.Id != incoming.Id) return;
                var shown = GetComponent<RunicBearPresentation>()?.Show(ring) == true;
                presentedCast = shown ? ring.Id : 0;
                UpdateBindings();
                var player = Player.m_localPlayer;
                var pv = player ? player.GetComponent<ZNetView>() : null;
                if (shown && pv && pv.IsValid() && pv.IsOwner() && !player.IsDead()
                    && Vector3.Distance(player.transform.position, incoming.Center) < 35)
                {
                    if (view.IsOwner()) Ack(ZNet.GetUID(), incoming.Id, pv.GetZDO().m_uid);
                    else view.InvokeRPC(sender, SorceryRpcIds.RunicBear.RingAck, incoming.Id, pv.GetZDO().m_uid);
                }
            }
            catch (Exception error)
            {
                presentedCast = 0; TelekineticBindings.Release(this);
                GetComponent<RunicBearPresentation>()?.ClearRing();
                RunicBearContent.Current?.Log.LogWarning("Rejected Runic Bear ring state/presentation: " + error.Message);
            }
        }
        private void Fly()
        {
            var active = ring;
            if (!launchLogged) { launchLogged = true; RunicBearContent.Current.Trace("launch " + ring.Id + " at " + Now); }
            var elapsed = Math.Min(ring.Lifetime, Math.Max(0, Now - ring.Launch));
            for (var i = 0; i < ring.Starts.Length; i++)
            {
                if ((ring.Stopped & (1 << i)) != 0) continue;
                var from = StoneRingRules.Position(ring.Starts[i], ring.Center, Math.Min(ring.Lifetime, lastFlight - ring.Launch), ring.Speed);
                var to = StoneRingRules.Position(ring.Starts[i], ring.Center, elapsed, ring.Speed);
                var path = to - from; var length = path.magnitude;
                // Overlap catches a target that stepped into a held stone before launch.
                var touching = Physics.OverlapSphereNonAlloc(from, StoneRingRules.StoneRadius, overlaps, Collision, QueryTriggerInteraction.Ignore);
                var struck = false;
                if (touching >= overlaps.Length) struck = true; // crowded collision buffers fail closed
                for (var j = 0; j < touching && !struck; j++)
                {
                    var collider = overlaps[j]; if (!collider || collider.transform.IsChildOf(transform)) continue;
                    Contact(collider, from, (ring.Center - ring.Starts[i]).normalized); if (ring != active) return; to = from; struck = true;
                }
                if (!struck && length > 0.0001f)
                {
                    var count = Physics.SphereCastNonAlloc(from, StoneRingRules.StoneRadius, path / length, hits, length, Collision, QueryTriggerInteraction.Ignore);
                    var closest = float.MaxValue; Collider contact = null; var point = to;
                    if (count >= hits.Length) struck = true;
                    for (var j = 0; j < count; j++)
                    {
                        var hit = hits[j]; if (!hit.collider || hit.collider.transform.IsChildOf(transform) || hit.distance >= closest) continue;
                        closest = hit.distance; contact = hit.collider; point = hit.point;
                    }
                    if (contact) { Contact(contact, point, path / length); if (ring != active) return; to = point; struck = true; }
                }
                if (struck || to == ring.Center || elapsed >= ring.Lifetime) { ring.Ends[i] = to; ring.Stopped |= 1 << i; Publish(); }
            }
            lastFlight = Now;
            if (ring.Stopped == (1 << ring.Starts.Length) - 1) Cancel("volley complete");
        }
        private void Contact(Collider collider, Vector3 point, Vector3 direction)
        {
            var active = ring; if (active == null) return;
            // Geometry and non-player characters stop a stone without taking damage.
            var player = collider.GetComponentInParent<Player>();
            if (!player || player.IsDead()) return;
            var pv = player.GetComponent<ZNetView>();
            if (!pv || !pv.IsValid() || !ring.TryDamagePlayer(pv.GetZDO().m_uid, Now)) return;
            var hit = new HitData { m_point = point, m_dir = direction, m_hitCollider = collider, m_ranged = true,
                m_dodgeable = true, m_blockable = true, m_hitType = HitData.HitType.EnemyHit };
            hit.m_damage.m_blunt = ring.Damage; hit.SetAttacker(bear);
            player.Damage(hit);
            RunicBearContent.Current.Trace($"cast={active.Id} hit={pv.GetZDO().m_uid} bluntRequested={active.Damage} hits={active.HitPlayers.Count} rawTotal={active.HitPlayers.Count * active.Damage}");
        }
        private void SetCooldown(double when)
        { view.GetZDO().Set(SorceryZdoKeys.RunicBear.Cooldown, (long)(when * TimeSpan.TicksPerSecond)); readyLogged = false; }
        internal void Cancel(string reason)
        {
            TelekineticBindings.Release(this);
            if (ring == null || ring.Phase == 0) return;
            if (view && view.IsValid() && view.IsOwner())
            {
                ring.Phase = 0; SetCooldown(Now + RunicBearContent.Current.Config.Cooldown.Value); Publish();
                // Completed state is delivered by RPC, but is not an active attack in saved ZDOs.
                view.GetZDO().Set(SorceryZdoKeys.RunicBear.RingState, Array.Empty<byte>());
                RunicBearContent.Current.Trace($"cancel/end {ring.Id}: {reason}; hitPlayers={ring.HitPlayers.Count}; rawTotalRequested={ring.HitPlayers.Count * ring.Damage}");
            }
            GetComponent<RunicBearPresentation>()?.ClearRing(); ring = null; awaitingSlam = false;
        }
        private void Died() => Cancel("death");
        private void UpdateBindings()
        {
            if (Holding && presentedCast == ring.Id) TelekineticBindings.Apply(this, view.GetZDO().m_uid, ring);
            else TelekineticBindings.Release(this);
        }
        internal void Shutdown() { if (shutdown) return; Cancel("unload/disable"); shutdown = true; GetComponent<RunicBearPresentation>()?.Shutdown(); }
        private void OnDisable() => Shutdown();
        private void OnDestroy()
        {
            Shutdown(); Instances.Remove(this); if (ai) Controllers.Remove(ai); if (bear) bear.m_onDeath -= Died;
            if (view) { view.Unregister(SorceryRpcIds.RunicBear.RingState); view.Unregister(SorceryRpcIds.RunicBear.RingAck); }
        }
    }

    // Native Humanoid exposes the animation callback but no event to subscribe to. Observe
    // only a Runic Bear's real bjorn_slam impact; keep its native roar, effects and damage.
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.OnAttackTrigger))]
    internal static class RunicBearSlamImpact
    {
        private static void Postfix(Humanoid __instance, Attack ___m_currentAttack)
        {
            var weapon = ___m_currentAttack?.GetWeapon();
            if (weapon?.m_dropPrefab && weapon.m_dropPrefab.name == RunicBearIds.Slam)
                __instance.GetComponent<RunicBearCombat>()?.SlamImpact();
        }
    }

    // MonsterAI exposes no pause-for-custom-attack callback. Stop only this component's AI
    // decision step; damage, animation, sleep, movement physics and every other creature remain native.
    [HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateAI))]
    internal static class RunicBearHoldAI
    {
        private static bool Prefix(MonsterAI __instance, ref bool __result)
        {
            if (!RunicBearCombat.Controllers.TryGetValue(__instance, out var ring) || !ring || !ring.Holding) return true;
            __instance.StopMoving(); __result = true; return false;
        }
    }
}
