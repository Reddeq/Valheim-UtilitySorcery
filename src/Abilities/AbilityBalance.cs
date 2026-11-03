using System;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities
{
    internal struct AbilityValues
    {
        internal float BaseCost, Cost, BaseDrain, Drain, BaseReserve, Reserve;
        internal float Range, Cooldown, AdditionalInvulnerability, DamageBonusPercent, VelocityBonusPercent, ThrowSpeed, ReturnSpeed, ThrowPower;
        internal float ControlSpeedBonus, ControlAccelerationBonus;
        internal int MaxSuspendedObjects;
    }
    // All UI quotes and gameplay consumers use these power-based values. Native
    // skills affect only Cost/Drain/Reserve, exactly once after power calculation.
    internal static class AbilityBalance
    {
        internal static bool Supports(string ability, string modifier) => ability == AbilityIds.Shift
            ? modifier == null || modifier == ModifierIds.AirShift || modifier == ModifierIds.ActiveDefensiveShift
                || modifier == ModifierIds.PassiveDefensiveShift || modifier == ModifierIds.OffensiveShift
            : ability == AbilityIds.Telekinesis && (modifier == null || modifier == ModifierIds.Recall || modifier == ModifierIds.Impulse
                || modifier == ModifierIds.QuickThrow || modifier == ModifierIds.Suspension);
        internal static float SkillMultiplier(float skill)
        {
            if (float.IsNaN(skill) || float.IsInfinity(skill)) throw new ArgumentOutOfRangeException(nameof(skill));
            return 1 - 0.002f * Math.Max(0, Math.Min(100, skill));
        }
        internal static AbilityValues Calculate(string ability, string modifier, int power, float skill, float baseThrowPower = 18)
        {
            if (power < 0 || power > Progression.SorceryProgression.MaximumElementLevel) throw new ArgumentOutOfRangeException(nameof(power));
            var result = new AbilityValues();
            var n = power;
            if (ability == AbilityIds.Shift)
            {
                switch (modifier)
                {
                    case null: result.Range = 5 + 0.5f * n; result.BaseCost = 5 + n; break;
                    case ModifierIds.PassiveDefensiveShift: result.BaseReserve = 10 + n; result.Cooldown = Math.Max(0, 30 - 0.2f * n); break;
                    case ModifierIds.ActiveDefensiveShift: result.BaseCost = 5 + n; result.AdditionalInvulnerability = 0.01f * n; break;
                    case ModifierIds.OffensiveShift: result.BaseCost = 1 + n; result.DamageBonusPercent = 1 + n; break;
                    case ModifierIds.AirShift: if (power != 0) throw new ArgumentOutOfRangeException(nameof(power)); break;
                    default: throw new ArgumentException("Unknown Shift modifier.", nameof(modifier));
                }
            }
            else if (ability == AbilityIds.Telekinesis)
            {
                switch (modifier)
                {
                    case null:
                        if (float.IsNaN(baseThrowPower) || float.IsInfinity(baseThrowPower) || baseThrowPower <= 0)
                            throw new ArgumentOutOfRangeException(nameof(baseThrowPower));
                        result.BaseDrain = 1 + 0.1f * n; result.BaseCost = 5 + n;
                        result.Range = 15 + 0.2f * n; result.ThrowPower = baseThrowPower + n;
                        result.ControlSpeedBonus = 0.05f * n; result.ControlAccelerationBonus = 0.1f * n; break;
                    case ModifierIds.Recall: result.BaseReserve = 10 + n; result.ReturnSpeed = 10 + n; break;
                    case ModifierIds.Impulse: result.BaseCost = 5 + n; result.VelocityBonusPercent = result.DamageBonusPercent = 5 + n; break;
                    case ModifierIds.QuickThrow: result.BaseCost = 5 + n; result.ThrowSpeed = 30 + n; break;
                    case ModifierIds.Suspension: result.BaseReserve = 20; result.MaxSuspendedObjects = 1 + n / 10; break;
                    default: throw new ArgumentException("Unknown Telekinesis modifier.", nameof(modifier));
                }
            }
            else throw new ArgumentException("Unknown ability.", nameof(ability));
            var discount = SkillMultiplier(skill);
            result.Cost = result.BaseCost * discount;
            result.Drain = result.BaseDrain * discount;
            result.Reserve = result.BaseReserve * discount;
            return result;
        }
        internal static AbilityValues Offensive(int shiftPower, int offensivePower, float skill)
        {
            var shift = Calculate(AbilityIds.Shift, null, shiftPower, skill);
            var modifier = Calculate(AbilityIds.Shift, ModifierIds.OffensiveShift, offensivePower, skill);
            modifier.Range = shift.Range;
            modifier.BaseCost += shift.BaseCost;
            modifier.Cost = modifier.BaseCost * SkillMultiplier(skill);
            return modifier;
        }
    }
}
