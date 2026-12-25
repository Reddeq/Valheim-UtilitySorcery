using System;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal static class DefensiveShiftDamagePolicy
    {
        private static readonly Func<Humanoid, ItemDrop.ItemData> Blocker = (Func<Humanoid, ItemDrop.ItemData>)Delegate.CreateDelegate(
            typeof(Func<Humanoid, ItemDrop.ItemData>), AccessTools.Method(typeof(Humanoid), "GetCurrentBlocker"));
        private static readonly AccessTools.FieldRef<Humanoid, float> BlockTimer = AccessTools.FieldRefAccess<Humanoid, float>("m_blockTimer");
        private static readonly AccessTools.FieldRef<Character, float> StaggerDamage = AccessTools.FieldRefAccess<Character, float>("m_staggerDamage");
        private static readonly Func<Character, float> StaggerThreshold = (Func<Character, float>)Delegate.CreateDelegate(
            typeof(Func<Character, float>), AccessTools.Method(typeof(Character), "GetStaggerTreshold"));
        internal static bool Direct(HitData hit)
        {
            // Native poison/burning ticks use ApplyDamage, not RPC_Damage. Explicit
            // types also exclude effects from mods that route their ticks via the RPC.
            switch (hit.m_hitType)
            {
                case HitData.HitType.EnemyHit: case HitData.HitType.PlayerHit:
                case HitData.HitType.Turret: case HitData.HitType.Catapult: return true;
                case HitData.HitType.Undefined: return hit.HaveAttacker() || hit.m_ranged || hit.m_dodgeable || hit.m_blockable;
                default: return false;
            }
        }
        internal static bool WouldDamage(Player player, HitData original)
        {
            if (player.InGodMode() || player.IsDebugFlying() || original.GetTotalDamage() <= 0) return false;
            // Native SE_Shield absorbs the entire hit, including the hit that breaks
            // its pool. Do not consume passive cooldown or mutate that shield in preview.
            foreach (var effect in player.GetSEMan().GetStatusEffects())
                if (effect is SE_Shield) return false;
            var hit = original.Clone();
            // Mirror only the native block calculations, on a cloned hit. Calling
            // BlockAttack for a preview would spend stamina, stagger, damage gear,
            // play VFX and send a counter-hit even if the incoming hit is avoided.
            if (hit.m_blockable && player.IsBlocking() && Vector3.Dot(hit.m_dir, player.transform.forward) <= 0)
                PreviewBlock(player, hit);
            hit.ApplyResistance(player.GetDamageModifiers(null), out _);
            hit.ApplyArmor(player.GetBodyArmor());
            return hit.GetTotalDamage() > 0;
        }
        private static void PreviewBlock(Player player, HitData hit)
        {
            var blocker = Blocker(player);
            if (blocker == null) return;
            var seman = player.GetSEMan();
            var timed = blocker.m_shared.m_timedBlockBonus > 1 && BlockTimer(player) != -1 && BlockTimer(player) < 0.25f;
            var power = blocker.GetBlockPower(player.GetSkillFactor(global::Skills.SkillType.Blocking));
            if (timed) { power *= blocker.m_shared.m_timedBlockBonus; seman.ModifyTimedBlockBonus(ref power); }
            if (blocker.m_shared.m_damageModifiers.Count > 0)
            {
                var resistance = new HitData.DamageModifiers();
                resistance.Apply(blocker.m_shared.m_damageModifiers);
                hit.ApplyResistance(resistance, out _);
            }
            var blockedDamage = hit.m_damage.Clone();
            blockedDamage.ApplyArmor(power);
            var absorbed = hit.GetTotalBlockableDamage() - blockedDamage.GetTotalBlockableDamage();
            var fraction = power > 0 ? Mathf.Clamp01(absorbed / power) : 0;
            var stamina = timed ? player.m_perfectBlockStaminaDrain : player.m_blockStaminaDrain * fraction;
            stamina += stamina * player.GetEquipmentBlockStaminaModifier();
            seman.ModifyBlockStaminaUsage(stamina, ref stamina, false);
            if (stamina > 0) stamina *= Game.m_staminaRate;
            var stagger = blockedDamage.GetTotalStaggerDamage();
            seman.ModifyStagger(stagger, ref stagger);
            var staggers = player.m_staggerDamageFactor > 0 && StaggerDamage(player) + stagger >= StaggerThreshold(player);
            // HaveStamina(0) checks current > 0 AFTER the native block drain.
            if (player.GetStamina() - stamina > 0 && !staggers) hit.BlockDamage(absorbed);
        }
    }
}
