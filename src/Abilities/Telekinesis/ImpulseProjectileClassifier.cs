using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class ImpulseProjectileClassifier
    {
        private static readonly AccessTools.FieldRef<Attack, Humanoid> Attacker = AccessTools.FieldRefAccess<Attack, Humanoid>("m_character");
        private static readonly AccessTools.FieldRef<Attack, ItemDrop.ItemData> Weapon = AccessTools.FieldRefAccess<Attack, ItemDrop.ItemData>("m_weapon");

        internal static ImpulseRejection Classify(Projectile projectile, Character owner, HitData hit, ItemDrop.ItemData item, Attack attack)
        {
            var direct = attack != null && item?.m_shared != null && hit != null
                && ReferenceEquals(Weapon(attack), item) && Attacker(attack) == owner
                && hit.GetAttacker() == owner;
            if (!projectile) return ImpulseRejection.InvalidLaunch;
            return ImpulseRules.Classify(direct, owner is Player, attack?.m_attackType ?? Attack.AttackType.None,
                item?.m_shared?.m_skillType ?? global::Skills.SkillType.None, hit?.m_skill ?? global::Skills.SkillType.None,
                attack?.m_attackEitr ?? 0, projectile.m_type,
                projectile.m_aoe != 0 || projectile.m_hitMidFlight || projectile.m_onlySpawnedProjectilesDealDamage);
        }

        internal static bool Finite(Vector3 value) => ImpulseRules.Finite(value.x)
            && ImpulseRules.Finite(value.y) && ImpulseRules.Finite(value.z);
    }
}
