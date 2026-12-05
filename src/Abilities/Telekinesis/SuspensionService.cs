using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Skills;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Runtime-only leases; the ordinary controller never owns these entries.
    internal sealed class SuspensionService : MonoBehaviour
    {
        private sealed class Entry
        {
            internal string Id;
            internal TelekinesisTargetAdapter Target;
            internal TelekinesisItemImpact ItemSnapshot;
            internal TelekinesisPhysicsController Physics;
            internal long Owner;
            internal Vector3 Offset, PreviousPosition;
            internal Quaternion Heading;
            internal float OutsideSince = -1;
        }

        internal static SuspensionService Current { get; private set; }
        internal SuspensionConfig Config { get; private set; }
        private TelekinesisConfig telekinesis;
        private SorceryPersistence progression;
        private SorceryAwakeningService awakening;
        private SkillService skills;
        private ManualLogSource log;
        private readonly List<Entry> entries = new List<Entry>(); // insertion order is FIFO
        private Player owner;
        private Vector3 previousPlayerPosition;
        private float capacity, nextWarning, nextRecalculate;
        private bool stopped;

        internal void Initialize(SuspensionConfig config, TelekinesisConfig physicsConfig, SorceryPersistence persistence,
            SorceryAwakeningService awakening, SkillService skills, ManualLogSource log)
        {
            Config = config; telekinesis = physicsConfig; progression = persistence;
            this.awakening = awakening; this.skills = skills; this.log = log; Current = this;
            progression.Changed += Changed;
            config.Enabled.SettingChanged += ConfigChanged;

            telekinesis.Enabled.SettingChanged += ConfigChanged;
        }

        internal bool Enabled(Player player) => !stopped && Config.Enabled.Value && telekinesis.Enabled.Value
            && PlayerAuthority.IsWorldReady && PlayerAuthority.IsLocalOwner(player)
            && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene() && !player.IsAttached()
            && progression.IsAwakened(player) && progression.AbilityAssigned(player, AbilityIds.Telekinesis)
            && progression.ModifierEnabled(player, AbilityIds.Telekinesis, ModifierIds.Suspension);

        // Read the same bounded reserve as ApplyReserve without recalculating food or leases.
        internal float ReservedConcentration(Player player) => owner == player
            ? capacity - SuspensionRules.AvailableMaximum(capacity, Reserve(player), entries.Count) : 0;
        private float Reserve(Player player) => AbilityBalanceRuntime.Get(player, AbilityIds.Telekinesis, ModifierIds.Suspension).Reserve;
        private int Limit(Player player, float maximum) => Math.Min(
            AbilityBalanceRuntime.Get(player, AbilityIds.Telekinesis, ModifierIds.Suspension).MaxSuspendedObjects,
            SuspensionRules.Capacity(maximum, Reserve(player)));
        internal static int PublishedLimit(ZDO character)
        {
            if (character == null || !character.GetBool(SorceryZdoKeys.Telekinesis.SuspensionAvailable, false)) return 0;
            var reserve = character.GetFloat(SorceryZdoKeys.Telekinesis.SuspensionReserve, 0);
            var limit = character.GetInt(SorceryZdoKeys.Telekinesis.SuspensionLimit, 0);
            var power = character.GetInt(SorceryZdoKeys.Telekinesis.SuspensionPower, -1);
            if (!TelekinesisPowerState.Valid(power, character.GetInt(SorceryZdoKeys.Telekinesis.SuspensionLearnedLevel, -1))
                || limit != AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.Suspension, power, 0).MaxSuspendedObjects) return 0;
            if (!TelekinesisBalance.Finite(reserve) || reserve < 8 || reserve > 10
                || limit != 3) return 0;
            return Math.Min(limit, SuspensionRules.Capacity(character.GetFloat(SorceryZdoKeys.Telekinesis.SuspensionCapacity, 0), reserve));
        }

        internal bool Available(Player player) => Enabled(player) && progression.SelectedAbility(player) == AbilityIds.Telekinesis;
        internal float Level(Player player) => PlayerAuthority.IsLocalOwner(player) ? skills.GetLevel(player, AbilityIds.Telekinesis) : 0;

        private void Changed(Player player)
        {
            if (player != Player.m_localPlayer) return;
            if (!Enabled(player)) ReleaseAll();
            awakening.Recalculate(player);
        }

        private void ConfigChanged(object sender, EventArgs args) => Changed(Player.m_localPlayer);

        // Runs last in the existing native food-value hook. Prior passive effects
        // determine availability first; Suspension can only evict its own FIFO.
        internal void ApplyReserve(Player player, ref float maximum)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            var enabled = Enabled(player);
            capacity = TelekinesisBalance.Finite(maximum) ? Mathf.Max(0, maximum) : 0;
            var count = enabled && (owner == null || owner == player)
                ? Limit(player, capacity) : 0;
            while (entries.Count > count) ReleaseAt(0);
            maximum = SuspensionRules.AvailableMaximum(capacity, Reserve(player), entries.Count);
            var zdo = player.GetComponent<ZNetView>().GetZDO();
            var selectedPower = AbilityBalanceRuntime.Power(player, AbilityIds.Telekinesis, ModifierIds.Suspension);
            var learnedLevel = AbilityBalanceRuntime.LearnedLevel(player, AbilityIds.Telekinesis, ModifierIds.Suspension);
            var changed = zdo.GetInt(SorceryZdoKeys.Telekinesis.SuspensionPower, -1) != selectedPower
                || zdo.GetInt(SorceryZdoKeys.Telekinesis.SuspensionLearnedLevel, -1) != learnedLevel
                || zdo.GetBool(SorceryZdoKeys.Telekinesis.SuspensionAvailable, false) != enabled
                || zdo.GetFloat(SorceryZdoKeys.Telekinesis.SuspensionCapacity, -1) != capacity
                || zdo.GetFloat(SorceryZdoKeys.Telekinesis.SuspensionReserve, -1) != Reserve(player)
                || zdo.GetInt(SorceryZdoKeys.Telekinesis.SuspensionLimit, 0) != AbilityBalanceRuntime.Get(player, AbilityIds.Telekinesis, ModifierIds.Suspension).MaxSuspendedObjects;
            if (changed)
            {
                zdo.Set(SorceryZdoKeys.Telekinesis.SuspensionPower, selectedPower);
                zdo.Set(SorceryZdoKeys.Telekinesis.SuspensionLearnedLevel, learnedLevel);
                zdo.Set(SorceryZdoKeys.Telekinesis.SuspensionAvailable, enabled);
                zdo.Set(SorceryZdoKeys.Telekinesis.SuspensionCapacity, capacity);
                zdo.Set(SorceryZdoKeys.Telekinesis.SuspensionReserve, Reserve(player));
                zdo.Set(SorceryZdoKeys.Telekinesis.SuspensionLimit,
                    AbilityBalanceRuntime.Get(player, AbilityIds.Telekinesis, ModifierIds.Suspension).MaxSuspendedObjects);
                ZDOMan.instance?.ForceSendZDO(zdo.m_uid);
            }
        }

        internal bool HasPreviewCapacity(Player player) => Available(player) && Limit(player, capacity) > 0;

        internal bool Prepare(Player player)
        {
            if (!Available(player)) return false;
            awakening.Recalculate(player);
            var limit = Limit(player, capacity);
            // Even an impossible new request frees the old suspensions, as specified.
            while (entries.Count > 0 && entries.Count >= limit) ReleaseAt(0);
            awakening.Recalculate(player);
            return limit > 0;
        }

        internal bool Adopt(Player player, string id, TelekinesisTargetAdapter target, TelekinesisPhysicsController physics, long networkOwner)
        {
            if (!Available(player) || !target.CanFollow(player) || entries.Exists(entry => entry.Id == id)) return false;
            awakening.Recalculate(player);
            if (entries.Count >= Limit(player, capacity)) return false;
            if (owner != player)
            {
                ReleaseAll(); owner = player; previousPlayerPosition = player.transform.position;
            }
            var heading = Heading(player);
            entries.Add(new Entry { Id = id, Target = target, Physics = physics, Owner = networkOwner,
                ItemSnapshot = new TelekinesisItemImpact(target),
                Heading = heading, Offset = Quaternion.Inverse(heading) * (target.Body.worldCenterOfMass - player.transform.position),
                PreviousPosition = target.Body.position });
            awakening.Recalculate(player);
            return true;
        }

        internal bool HasAimed(Player player) => FindAimed(player) >= 0;
        internal bool CanReclaim(Player player, string id)
        {
            if (owner != player || !Available(player)) return false;
            var lease = TelekinesisNetworkManager.Current ? TelekinesisNetworkManager.Current.Get(id) : null;
            if (lease == null || lease.Phase != TelekinesisPhase.Suspended || lease.Peer != ZNet.GetUID()
                || lease.Character != player.GetZDOID()) return false;
            var entry = entries.Find(value => value.Id == id);
            return entry != null && entry.Target.CanControl(player) && entry.ItemSnapshot.Unchanged
                && entry.Target.View.GetZDO().m_uid == lease.Object && entry.Target.View.GetZDO().GetOwner() == entry.Owner;
        }

        internal void CompleteReclaim(Player player, string id)
        {
            if (owner != player) return;
            var index = entries.FindIndex(value => value.Id == id);
            if (index < 0) return;
            entries.RemoveAt(index); // The same live lease now belongs to ordinary Telekinesis.
            awakening.Recalculate(player);
        }

        internal bool ReleaseAimed(Player player)
        {
            if (!AbilityInputState.CanCast(player)) return false;
            var index = FindAimed(player);
            if (index < 0) return false;
            ReleaseAt(index); awakening.Recalculate(player); return true;
        }

        private int FindAimed(Player player)
        {
            if (player != owner || !Available(player)) return -1;
            var best = -1; var angle = float.PositiveInfinity; var distance = float.PositiveInfinity;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var lease = TelekinesisNetworkManager.Current ? TelekinesisNetworkManager.Current.Get(entry.Id) : null;
                if (lease == null || lease.Phase != TelekinesisPhase.Suspended || lease.Peer != ZNet.GetUID()
                    || !entry.Target.CanFollow(player)) continue;
                if (SuspensionTargeting.Score(player, entry.Target, Config.AimToleranceDegrees.Value, out var a, out var d)
                    && (a < angle || a == angle && d < distance))
                { best = i; angle = a; distance = d; }
            }
            return best;
        }

        private static Quaternion Heading(Player player)
        {
            var forward = Vector3.ProjectOnPlane(player.transform.forward, Vector3.up);
            return Quaternion.LookRotation(forward.sqrMagnitude > 0.001f ? forward : Vector3.forward, Vector3.up);
        }

        private void FixedUpdate()
        {
            if (Config == null || stopped) return;
            try { Tick(); }
            catch (Exception error)
            {
                log.LogError("Suspension following failed; releasing objects: " + error);
                ReleaseAll(); awakening.Recalculate(owner);
            }
        }

        private void Tick()
        {
            if (entries.Count == 0) return;
            var player = Player.m_localPlayer;
            if (Time.realtimeSinceStartup >= nextRecalculate)
            {
                nextRecalculate = Time.realtimeSinceStartup + 0.2f;
                awakening.Recalculate(player);
            }
            if (entries.Count == 0) return; // Recalculation may have evicted the last entry.
            var network = TelekinesisNetworkManager.Current;
            if (player != owner || !Enabled(owner) || !network || !network.Ready
                || Vector3.Distance(owner.transform.position, previousPlayerPosition) > 20)
            { ReleaseAll(); awakening.Recalculate(owner); return; }
            previousPlayerPosition = owner.transform.position;
            var level = AbilityBalanceRuntime.Power(owner, AbilityIds.Telekinesis);
            var range = telekinesis.Range(level);
            var now = Time.realtimeSinceStartup;
            var warned = false; var changed = false;
            for (var i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i]; var target = entry.Target; var lease = network.Get(entry.Id);
                if (lease != null && lease.Phase == TelekinesisPhase.Held && lease.ResumeOrder > 0)
                {
                    entries.RemoveAt(i); changed = true;
                    continue; // Never add passive forces after the server grants ordinary holding.
                }
                if (lease == null || lease.Phase != TelekinesisPhase.Suspended
                    || now - lease.Updated > telekinesis.NetworkTimeout.Value || !target.CanFollow(owner) || !entry.ItemSnapshot.Unchanged
                    || target.View.GetZDO().m_uid != lease.Object || target.View.GetZDO().GetOwner() != entry.Owner
                    || !TelekinesisPermissions.Allowed(owner.GetPlayerID(), entry.PreviousPosition, target.Body.position, lease.Radius))
                { ReleaseAt(i); changed = true; continue; }
                entry.PreviousPosition = target.Body.position;
                var outside = target.DistanceTo(owner.transform.position) > range;
                if (SuspensionRules.RangeExpired(outside, now, Config.OutOfRangeTimeoutSeconds.Value, ref entry.OutsideSince))
                { ReleaseAt(i); changed = true; continue; }
                warned |= outside;
                entry.Heading = Quaternion.Slerp(entry.Heading, Heading(owner), 1 - Mathf.Exp(-6 * Time.fixedDeltaTime));
                var destination = owner.transform.position + entry.Heading * entry.Offset;
                if (!TelekinesisPermissions.Allowed(owner.GetPlayerID(), target.Body.position, destination, lease.Radius)
                    || !entry.Physics.TryApplyAt(destination, level, Time.fixedDeltaTime))
                { ReleaseAt(i); changed = true; }
            }
            if (warned && now >= nextWarning)
            {
                nextWarning = now + Config.OutOfRangeWarningInterval.Value;
                AbilityEffectEvents.Failure(owner, AbilityIds.Telekinesis, AbilityResult.Failed(AbilityFailure.InvalidTarget));
            }
            if (changed) awakening.Recalculate(owner);
        }

        private void ReleaseAt(int index)
        {
            var entry = entries[index]; entries.RemoveAt(index);
            if (TelekinesisNetworkManager.Current) TelekinesisNetworkManager.Current.Release(entry.Id);
            // Forces only: native buoyancy, joints, mass, inventories and gravity
            // were never changed and need no restoration, even after disconnect.
        }

        private void ReleaseAll() { while (entries.Count > 0) ReleaseAt(0); }
        internal void ReleaseForTransition(Player player) { if (owner == player) ReleaseAll(); }

        internal void Shutdown()
        {
            if (stopped) return;
            stopped = true; ReleaseAll();
            if (progression != null) progression.Changed -= Changed;
            if (Config != null)
            {
                Config.Enabled.SettingChanged -= ConfigChanged;

                telekinesis.Enabled.SettingChanged -= ConfigChanged;
            }
            awakening?.Recalculate(Player.m_localPlayer);
            if (Current == this) Current = null;
        }

        private void OnDisable() { if (Config != null) Shutdown(); }
        private void OnDestroy() => Shutdown();
    }
}
