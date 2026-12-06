using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // StatusEffect.ModifyAttack runs per target and cannot delimit one whole swing or
    // consume a miss. The native melee/area execution methods have no public event.
    // Scope the public attack multiplier to that execution and always restore it,
    // including exceptions. Native damage/RPC/PvP/resistance handling stays authoritative.
    [HarmonyPatch]
    internal static class OffensiveShiftBuffHooks
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return typeof(Attack).GetMethod("DoMeleeAttack", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingMethodException(typeof(Attack).FullName, "DoMeleeAttack");
            yield return typeof(Attack).GetMethod("DoAreaAttack", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingMethodException(typeof(Attack).FullName, "DoAreaAttack");
        }
        internal struct AttackState { internal bool Applied; internal float Original; }
        private static void Prefix(Attack __instance, Humanoid ___m_character, ItemDrop.ItemData ___m_weapon, out AttackState __state)
        {
            __state = default;
            if (Entanglement.EntanglementNativeMelee.IsPhantom(__instance)) return;
            if (!(___m_character is Player player) || !PlayerAuthority.IsLocalOwner(player) || player.IsDead()
                || !OffensiveShiftRules.Melee(__instance.m_attackType, ___m_weapon?.m_shared?.m_skillType ?? global::Skills.SkillType.None)) return;
            OffensiveShiftAttackFollow.AlignAtHit(__instance, player);
            var manager = player.GetSEMan();
            var buff = manager.GetStatusEffect(OffensiveShiftBuffService.EffectHash) as OffensiveShiftBuff;
            if (!buff || buff.IsDone()) return;
            var multiplier = 1f + buff.BonusPercent / 100f;
            if (!manager.RemoveStatusEffect(buff)) return;
            __state = new AttackState { Applied = true, Original = __instance.m_damageMultiplier };
            __instance.m_damageMultiplier *= multiplier;
        }
        private static Exception Finalizer(Attack __instance, AttackState __state, Exception __exception)
        {
            if (__state.Applied) __instance.m_damageMultiplier = __state.Original;
            return __exception;
        }
    }
}
