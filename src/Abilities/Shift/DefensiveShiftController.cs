using System;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    [DisallowMultipleComponent]
    internal sealed class DefensiveShiftController : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<Player, float> QueueTimer = AccessTools.FieldRefAccess<Player, float>("m_queuedDodgeTimer");
        private static readonly AccessTools.FieldRef<Player, Vector3> QueueDirection = AccessTools.FieldRefAccess<Player, Vector3>("m_queuedDodgeDir");
        private static readonly AccessTools.FieldRef<Player, bool> InvincibleCached = AccessTools.FieldRefAccess<Player, bool>("m_dodgeInvincibleCached");
        private static readonly Action<Player> ClearActions = (Action<Player>)Delegate.CreateDelegate(
            typeof(Action<Player>), AccessTools.Method(typeof(Player), "ClearActionQueue"));
        private readonly DefensiveShiftTargetResolver resolver = new DefensiveShiftTargetResolver();
        private readonly ShiftTeleport teleport = new ShiftTeleport();
        private readonly DefensiveDodgeClock dodge = new DefensiveDodgeClock();
        private Player player;
        private ZNetView view;
        private DefensiveShiftService service;
        private double ready;
        private int lastPassiveFrame = -1;
        private bool stopped, ownsImmunity;
        private float nextPassiveDiagnostic;
        private string lastPassiveDiagnostic;
        private float nextActiveDiagnostic;
        internal bool ReserveAvailable;
        internal void PublishReserveState(bool selected)
        {
            if (!view || !view.IsValid() || !PlayerAuthority.IsLocalOwner(player)) return;
            var state = !selected ? Equipment.PassiveEffectState.Disabled
                : ReserveAvailable ? Equipment.PassiveEffectState.Ready : Equipment.PassiveEffectState.Unavailable;
            var zdo = view.GetZDO();
            if (zdo.GetInt(SorceryZdoKeys.DefensiveShift.PassiveIndicator, 0) != (int)state)
                zdo.Set(SorceryZdoKeys.DefensiveShift.PassiveIndicator, (int)state);
        }
        // Do not expose this clock as Player.InDodge: Humanoid.IsBlocking uses that
        // method to drop the shield/combat stance. Only queue handling and the native
        // immunity cache need our separate defensive state.
        internal void Initialize(Player owner, DefensiveShiftService services)
        {
            player = owner; view = owner.GetComponent<ZNetView>(); service = services;
            RestoreCooldown();
            owner.m_onDeath += Death;
        }
        internal static double Now => ZNet.instance ? ZNet.instance.GetTime().Ticks / (double)TimeSpan.TicksPerSecond : 0;
        private void RestoreCooldown()
        {
            if (!ZNet.instance || !view || !view.IsValid()) return;
            var data = service.Progression.Snapshot(player);
            var saved = data != null && data.passiveDefensiveShiftCooldownWorld == ZNet.instance.GetWorldUID()
                ? data.passiveDefensiveShiftCooldownUntil : 0;
            ready = Math.Max(saved, view.GetZDO().GetLong(SorceryZdoKeys.DefensiveShift.Cooldown, 0) / (double)TimeSpan.TicksPerSecond);
            // Publish the restored gameplay deadline too, so late observers see the
            // same cooldown without loading another player's progression data.
            if (PlayerAuthority.IsLocalOwner(player))
                view.GetZDO().Set(SorceryZdoKeys.DefensiveShift.Cooldown, (long)(ready * TimeSpan.TicksPerSecond));
        }
        internal bool UpdateDodge(float dt)
        {
            if (stopped || !service.Eligible(player)) { CancelDodge(); return false; }
            if (dodge.Running)
            {
                // Native dedicated Dodge can enqueue again while our custom
                // phase is running. Drop that buffer even on the final tick.
                QueueTimer(player) = dodge.ConsumeQueuedDodge(dt);
                SetImmunity(dodge.Invincible);
                return true;
            }
            if (ownsImmunity) SetImmunity(false);
            // A previous owner can disappear during immunity. Clear only our stale
            // state on takeover, before vanilla compares its own cached dodge flag.
            if (view.GetZDO().GetLong(SorceryZdoKeys.DefensiveShift.ImmunityUntil, 0) != 0) SetImmunity(false);
            if (QueueTimer(player) - dt <= 0 || !service.Config.ActiveDefensiveShiftEnabled.Value
                || !service.ModifierEnabled(player, ModifierIds.ActiveDefensiveShift) || SorceryUI.GameplayBlocked) return false;
            if (!AbilityInputState.CanCast(player) || !player.IsOnGround() || player.IsEncumbered())
            {
                DiagnoseActive($"native dodge gate: grounded={player.IsOnGround()}, attack={player.InAttack()}, encumbered={player.IsEncumbered()}, dodge={player.InDodge()}, stagger={player.IsStaggering()}");
                return false;
            }
            var values = AbilityBalanceRuntime.Get(player, AbilityIds.Shift, ModifierIds.ActiveDefensiveShift);
            var cost = values.Cost;
            var resource = Concentration.ConcentrationService.Current;
            if (resource?.CanSpend(player, cost) != true)
            { DiagnoseActive("insufficient Concentration"); return false; }
            var hasDestination = resolver.TryResolve(player, QueueDirection(player),
                service.Config.ActiveDefensiveShiftDistance.Value, service.Balance.ShiftMaxSlope.Value, out var destination);
            var origin = player.transform.position;
            if (!hasDestination)
            {
                // A failed search is not a failed dodge if we can safely phase
                // in the current position. Never bypass authority or world readiness.
                if (!CanFlashAt(origin))
                { DiagnoseActive(resolver.LastFailure); return false; }
                destination = origin;
            }
            if (!resource.TrySpend(player, cost)) return false;
            var activated = false;
            try
            {
                // A stationary phase must NOT invoke ShiftTeleport: it would
                // reset native movement/ground contacts and notify travel listeners.
                activated = ExecuteDefensiveMovement(hasDestination, teleport, player, origin, destination);
                if (!activated) { dodge.Cancel(); return false; }
            }
            catch (Exception error) { dodge.Cancel(); service.Log.LogError("Active Defensive Shift execution failed: " + error); return false; }
            finally { if (!activated) resource.Refund(player, cost); }
            QueueTimer(player) = 0;
            ClearActions(player);
            dodge.Begin(values.AdditionalInvulnerability);
            SetImmunity(true);
            AwardShiftExperience();
            service.Effects.EmitDefensive(player, origin, destination, false);
            return true;
        }
        private bool CanFlashAt(Vector3 origin)
        {
            if (!resolver.CanFlashInPlace || !service.Eligible(player)
                || !view || !view.IsValid() || !view.IsOwner()
                || !ZNetScene.instance || !ZNetScene.instance.IsAreaReady(origin)) return false;
            var collider = player.GetCollider();
            return collider && collider.enabled;
        }

        internal static bool ExecuteDefensiveMovement(bool hasDestination, ShiftTeleport teleport, Player player, Vector3 origin, Vector3 destination) =>
            !hasDestination || teleport.Execute(player, origin, destination).Success;

        private void SetImmunity(bool value)
        {
            if (!value && player) InvincibleCached(player) = false;
            if (!view || !view.IsValid() || !view.IsOwner()) { ownsImmunity = false; return; }
            InvincibleCached(player) = value;
            view.GetZDO().Set(ZDOVars.s_dodgeinv, value);
            view.GetZDO().Set(SorceryZdoKeys.DefensiveShift.ImmunityUntil, value
                ? (long)((Now + dodge.RemainingImmunity) * TimeSpan.TicksPerSecond) : 0L);
            ownsImmunity = value;
        }
        private void CancelDodge()
        {
            dodge.Cancel();
            if (ownsImmunity) SetImmunity(false);
        }
        internal bool TryPrevent(HitData hit)
        {
            if (stopped || !service.Eligible(player) || !service.Config.PassiveDefensiveShiftEnabled.Value
                || !service.ModifierEnabled(player, ModifierIds.PassiveDefensiveShift) || lastPassiveFrame == Time.frameCount) return false;
            ready = Math.Max(ready, view.GetZDO().GetLong(SorceryZdoKeys.DefensiveShift.Cooldown, 0) / (double)TimeSpan.TicksPerSecond);
            if (Now < ready || !DefensiveShiftDamagePolicy.Direct(hit)
                || player.GetHealth() <= 0 || hit.m_dodgeable && player.IsDodgeInvincible()) return false;
            var attacker = hit.GetAttacker();
            if (hit.HaveAttacker() && !attacker || attacker is Player && !player.IsPVPEnabled() && !hit.m_ignorePVP) return false;
            // Recompute the priority-ordered Concentration reservations before activation.
            service.Awakening.Recalculate(player);
            if (!ReserveAvailable)
            {
                DiagnosePassive("insufficient Concentration capacity for passive protection");
                return false;
            }
            if (player.InGodMode() || player.IsDebugFlying())
            { DiagnosePassive("god mode or debug flight is active; native protection takes priority"); return false; }
            var preview = hit.Clone();
            if (attacker && !attacker.IsPlayer() && Game.instance)
                preview.ApplyModifier(Game.instance.GetDifficultyDamageScalePlayer(player.transform.position) * Game.m_enemyDamageRate);
            if (!DefensiveShiftDamagePolicy.WouldDamage(player, preview))
            { DiagnosePassive("hit is absorbed by native block, shield or resistance"); return false; }
            var hasDestination = resolver.TryEscape(player, hit, service.Config, service.Balance.ShiftMaxSlope.Value, out var destination);
            var origin = player.transform.position;
            if (!hasDestination)
            {
                if (!CanFlashAt(origin))
                { DiagnosePassive("no safe supported escape destination/path: " + resolver.LastFailure); return false; }
                destination = origin;
            }
            // Both escape and stationary phase consume the very same passive
            // cooldown and cancel only this incoming hit. Never start the active
            // dodge clock or grant an extra immunity window here.
            try { if (!ExecuteDefensiveMovement(hasDestination, teleport, player, origin, destination)) return false; }
            catch (Exception error) { service.Log.LogError("Passive Defensive Shift execution failed: " + error); return false; }
            lastPassiveFrame = Time.frameCount;
            ready = Now + AbilityBalanceRuntime.Get(player, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift).Cooldown;
            view.GetZDO().Set(SorceryZdoKeys.DefensiveShift.Cooldown, (long)(ready * TimeSpan.TicksPerSecond));
            // Additive v3 save fields retain cooldown on reconnect in the same world.
            if (!service.Progression.Update(player, data =>
                { data.passiveDefensiveShiftCooldownWorld = ZNet.instance.GetWorldUID(); data.passiveDefensiveShiftCooldownUntil = ready; return true; }))
                service.Log.LogWarning("Passive Shift succeeded, but cooldown could not be saved; live ZDO cooldown retained.");
            AwardShiftExperience();
            service.Effects.EmitDefensive(player, origin, destination, true);
            return true;
        }
        private void AwardShiftExperience()
        {
            // Defensive activations bypass AbilityController; use ordinary Shift's XP setting
            // only after successful movement or stationary phase and committing activation guards.
            var gain = service.Balance.ShiftSkillGain.Value;
            if (gain > 0f && !service.Skills.AddExperience(player, AbilityIds.Shift, gain))
                service.Log.LogWarning("Successful defensive Shift could not award native skill XP.");
        }
        private void DiagnoseActive(string reason)
        {
            if ((!service.Balance.DebugMode.Value && !service.Balance.EnableDebugLogging.Value)
                || Time.unscaledTime < nextActiveDiagnostic) return;
            nextActiveDiagnostic = Time.unscaledTime + 1f;
            service.Log.LogInfo("[Defensive Shift] Active skipped: " + reason);
        }

        private void DiagnosePassive(string reason)
        {
            if (!service.Balance.DebugMode.Value && !service.Balance.EnableDebugLogging.Value
                || lastPassiveDiagnostic == reason || Time.unscaledTime < nextPassiveDiagnostic) return;
            lastPassiveDiagnostic = reason;
            nextPassiveDiagnostic = Time.unscaledTime + 3;
            service.Log.LogInfo("[Defensive Shift] Passive skipped: " + reason);
        }
        internal void Reload() { CancelDodge(); ready = 0; lastPassiveFrame = -1; RestoreCooldown(); }
        private void Death() { CancelDodge(); ReserveAvailable = false; service.Recalculate(player); }
        internal void Shutdown()
        {
            if (stopped) return;
            stopped = true; CancelDodge(); PublishReserveState(false);
            if (player) player.m_onDeath -= Death;
        }
        private void OnDisable() => CancelDodge();
        private void Update()
        {
            // This only guards a running dodge. Native owner-only UpdateDodge no
            // longer runs after losing ownership, so it cannot clear our local clock.
            if (dodge.Running && (!PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady
                || player.IsDead() || player.IsTeleporting() || player.InCutscene())) CancelDodge();
        }
        private void OnDestroy() => Shutdown();
    }
}

