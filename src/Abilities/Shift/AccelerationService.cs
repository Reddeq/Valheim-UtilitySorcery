using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Concentration;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // One paid physics step at a time. A depleted sprint stays ordinary until
    // the player stops sprinting, avoiding rapid regen/boost oscillation.
    internal sealed class AccelerationDrain
    {
        private IDisposable continuous;
        private ConcentrationPool activePool;
        private bool exhausted;
        internal bool Pay(ConcentrationPool pool, float seconds, float drain)
        {
            if (exhausted || pool == null || !ConcentrationPool.Valid(seconds) || seconds <= 0f
                || !ConcentrationPool.Valid(drain) || drain <= 0f) return false;
            if (activePool != pool) Stop(false);
            if (!pool.TrySpend(seconds * drain))
            {
                Stop(false);
                exhausted = true;
                return false;
            }
            continuous ??= pool.BeginContinuous();
            activePool = pool;
            return true;
        }

        internal void Stop(bool resetSprint)
        {
            continuous?.Dispose();
            continuous = null;
            activePool = null;
            if (resetSprint) exhausted = false;
        }
    }

    // Only the native walking sprint branch is augmented; CheckRun has already
    // charged normal stamina and approved running. No transform or velocity
    // writes, no extra stamina calls, no changes to base run speed fields.
    internal sealed class AccelerationService : MonoBehaviour
    {
        private static AccelerationService current;
        private readonly AccelerationDrain drain = new AccelerationDrain();
        private SorceryPersistence progression;
        private ModConfig config;
        private Harmony patches;
        private ManualLogSource log;
        private Player owner;
        private SpectralShiftTrail trail;
        private bool trailing, vfxFailed;
        private float lastPaid = float.NegativeInfinity;

        internal void Initialize(SorceryPersistence persistence, ModConfig settings, ManualLogSource logger)
        {
            progression = persistence; config = settings; log = logger;
            patches = new Harmony(ModConstants.PluginGuid + ".acceleration");
            try
            {
                var target = typeof(Character).GetMethod("UpdateWalking", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(float) }, null);
                if (target == null) throw new MissingMethodException("Character.UpdateWalking(float)");
                patches.Patch(target,
                    transpiler: new HarmonyMethod(typeof(AccelerationService), nameof(Transpiler)),
                    postfix: new HarmonyMethod(typeof(AccelerationService), nameof(AfterWalking)));
                current = this;
            }
            catch (Exception error)
            {
                log.LogError("Acceleration hook unavailable: " + error);
                Shutdown();
            }
        }

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var speed = typeof(Character).GetMethod("GetRunSpeedFactor", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var apply = typeof(AccelerationService).GetMethod(nameof(Apply), BindingFlags.Static | BindingFlags.NonPublic);
            if (speed == null || apply == null || code.Count(i => i.operand is MethodInfo method && method == speed) != 1)
                throw new InvalidOperationException("Expected one native sprint speed factor in UpdateWalking.");
            foreach (var instruction in code)
            {
                yield return instruction;
                if (!(instruction.operand is MethodInfo method) || method != speed) continue;
                // The vanilla factor is already on the stack. Pass the current
                // character and the exact native physics delta to our multiplier.
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Call, apply);
            }
        }

        private static float Apply(float vanilla, Character character, float dt)
        {
            var service = current;
            if (service != null && character is Player player && PlayerAuthority.IsLocalOwner(player))
                return service.ApplySprint(vanilla, player, dt);
            return vanilla;
        }

        private bool Eligible(Player player) => PlayerAuthority.IsWorldReady && PlayerAuthority.IsLocalOwner(player)
            && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene() && !player.IsAttached()
            && !player.IsDebugFlying() && !SorceryUI.GameplayBlocked && player.IsOnGround() && !player.IsSwimming()
            && !player.InDodge() && !player.IsStaggering() && player.CanMove()
            && progression.ModifierEnabled(player, AbilityIds.Shift, ModifierIds.Acceleration)
            && progression.AbilityAssigned(player, AbilityIds.Shift);

        private float ApplySprint(float vanilla, Player player, float dt)
        {
            if (owner != player)
            {
                Stop(true);
                owner = player;
            }
            if (!Eligible(player) || !ConcentrationPool.Valid(vanilla) || vanilla <= 0f)
            {
                Stop(true);
                return vanilla;
            }
            if (lastPaid == Time.fixedTime) return vanilla * (1f + AbilityBalanceRuntime.Get(player, AbilityIds.Shift, ModifierIds.Acceleration).VelocityBonusPercent / 100f);
            var values = AbilityBalanceRuntime.Get(player, AbilityIds.Shift, ModifierIds.Acceleration);
            if (!drain.Pay(ConcentrationService.Current?.Get(player), dt, values.Drain))
            {
                Stop(false);
                return vanilla;
            }
            lastPaid = Time.fixedTime;
            if (!vfxFailed)
            {
                try { UpdateTrail(player); }
                catch (Exception error)
                {
                    vfxFailed = true;
                    if (trail) { trail.Dispose(); trail = null; }
                    trailing = false;
                    log.LogWarning("Acceleration visual trail disabled: " + error.Message);
                }
            }
            return vanilla * (1f + values.VelocityBonusPercent / 100f);
        }

        private static void AfterWalking(Character __instance)
        {
            var service = current;
            if (service != null && __instance == service.owner && service.lastPaid != Time.fixedTime)
                service.Stop(!service.owner.IsRunning());
        }

        private void UpdateTrail(Player player)
        {
            if (!config.ShiftVfxEnabled.Value || LocalPresentationSettings.Reduced)
            {
                if (trailing) trail?.End();
                trailing = false;
                return;
            }
            if (!trail) trail = SpectralShiftTrail.Create(new Color(.65f, .46f, 1f), .18f);
            if (!trailing) { trail.Begin(player); trailing = true; }
        }

        private void Update()
        {
            if (!owner) { Stop(true); return; }
            if (!Eligible(owner) || !owner.IsRunning()) { Stop(true); return; }
            // Swimming, falling or another replacement movement path can skip
            // UpdateWalking entirely. Release the regeneration lease promptly.
            if (Time.time - lastPaid > .1f) Stop(false);
        }

        private void Stop(bool resetSprint)
        {
            drain.Stop(resetSprint);
            lastPaid = float.NegativeInfinity;
            if (trail && trailing) trail.End();
            trailing = false;
        }

        internal void Shutdown()
        {
            if (current == this) current = null;
            Stop(true);
            if (trail) { trail.Dispose(); trail = null; }
            try { patches?.UnpatchSelf(); }
            catch (Exception error) { log?.LogError("Acceleration hook cleanup failed: " + error); }
            patches = null;
            owner = null;
        }
        private void OnDisable() => Stop(true);
        private void OnDestroy() => Shutdown();
    }
}
