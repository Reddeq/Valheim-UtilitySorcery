using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public enum ImpulseRejection { None, UnconfirmedSource, NotPlayerOwned, Magic, AreaEffect, UnsupportedCategory, InvalidLaunch }

    // Pure policy, independent of the selected slot, skill level and cosmetic Mark visibility.
    public static class ImpulseRules
    {
        public static bool Available(PlayerSorceryData data) => data?.FirstAwakeningCompleted == true
            && SorceryProgression.FindAbility(data, AbilityIds.Telekinesis) != null
            && data.slots.Exists(slot => slot.abilityId == AbilityIds.Telekinesis)
            && SorceryProgression.Parameter(data, AbilityIds.Telekinesis, ModifierIds.Impulse);

        public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static bool ValidBalance(float cost, float velocity, float damage) => Finite(cost) && cost >= 0
            && Finite(velocity) && velocity >= 0 && Finite(damage) && damage >= 0;
        public static bool CanPay(float available, float cost, float rate) => Finite(available) && available >= 0
            && Finite(cost) && cost >= 0 && Finite(rate) && rate >= 0 && Finite(cost * rate) && available >= cost * rate;

        public static ImpulseRejection Classify(bool directWeaponSource, bool playerOwner, Attack.AttackType attack,
            global::Skills.SkillType weaponSkill, global::Skills.SkillType hitSkill, float attackEitr, ProjectileType category, bool areaEffect)
        {
            if (!directWeaponSource || (attack != Attack.AttackType.Projectile && attack != Attack.AttackType.TriggerProjectile))
                return ImpulseRejection.UnconfirmedSource;
            if (!playerOwner) return ImpulseRejection.NotPlayerOwned;
            if (!Finite(attackEitr) || attackEitr != 0 || Magic(weaponSkill) || Magic(hitSkill)) return ImpulseRejection.Magic;
            if (areaEffect) return ImpulseRejection.AreaEffect;
            // ProjectileType is a flags enum. Accept physical combinations as well
            // as None (unset mod prefabs), but reject mixed physical/magical flags.
            const ProjectileType physical = ProjectileType.Physical | ProjectileType.Arrow | ProjectileType.Bolt
                | ProjectileType.Spear | ProjectileType.Harpoon | ProjectileType.Missile;
            return (category & ~physical) == 0 ? ImpulseRejection.None : ImpulseRejection.UnsupportedCategory;
        }

        private static bool Magic(global::Skills.SkillType skill) => skill == global::Skills.SkillType.ElementalMagic || skill == global::Skills.SkillType.BloodMagic;

        public static Vector3 LaunchVelocity(Vector3 original, float multiplier) => original * multiplier;

        public static HitData.DamageTypes DirectDamage(HitData.DamageTypes damage, float multiplier)
        {
            // Character.RPC_Damage extracts these three channels into native DoTs. Never
            // call DamageTypes.Modify: it would also amplify burn/poison/spirit payloads.
            damage.m_damage *= multiplier;
            damage.m_blunt *= multiplier;
            damage.m_slash *= multiplier;
            damage.m_pierce *= multiplier;
            damage.m_chop *= multiplier;
            damage.m_pickaxe *= multiplier;
            damage.m_frost *= multiplier;
            damage.m_lightning *= multiplier;
            return damage;
        }

        public static bool FiniteDamage(HitData.DamageTypes damage) => Finite(damage.m_damage) && Finite(damage.m_blunt)
            && Finite(damage.m_slash) && Finite(damage.m_pierce) && Finite(damage.m_chop) && Finite(damage.m_pickaxe)
            && Finite(damage.m_frost) && Finite(damage.m_lightning);
    }
}
