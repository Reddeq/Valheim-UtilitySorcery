using System;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;

namespace ReddeqsUtilitySorcery.Abilities
{
    internal struct AbilityValues
    {
        internal float BaseCost, Cost, BaseDrain, Drain, BaseReserve, Reserve;
        internal float Range, Cooldown, AdditionalInvulnerability, DamageBonusPercent, VelocityBonusPercent, ThrowSpeed, ReturnSpeed, ThrowPower;
        internal float ControlSpeedBonus, ControlAccelerationBonus, VerticalHeight, Duration;
        internal int MaxSuspendedObjects;
    }
    // Fixed ability and modifier statistics. Only native skills reduce Concentration expenditure.
    internal static class AbilityBalance
    {
        internal const float AfterimageDuration = 10f;
        internal const float AfterimageFadeDuration = 2f;
        internal static bool Supports(string ability, string modifier) => ability == AbilityIds.Shift
            ? modifier == null || modifier == ModifierIds.AirShift || modifier == ModifierIds.ActiveDefensiveShift
                || modifier == ModifierIds.PassiveDefensiveShift || modifier == ModifierIds.OffensiveShift
            : ability == AbilityIds.Telekinesis && (modifier == null || modifier == ModifierIds.Recall || modifier == ModifierIds.Impulse
                || modifier == ModifierIds.QuickThrow || modifier == ModifierIds.Suspension
                || modifier == ModifierIds.Push || modifier == ModifierIds.Pull || modifier == ModifierIds.WaterWard)
                || ability == AbilityIds.Clairvoyance && (modifier == null || modifier == ModifierIds.Afterimage || modifier == ModifierIds.CatsEye);
        internal static float SkillMultiplier(float skill)
        {
            if (float.IsNaN(skill) || float.IsInfinity(skill)) throw new ArgumentOutOfRangeException(nameof(skill));
            return 1 - 0.002f * Math.Max(0, Math.Min(100, skill));
        }
        internal static AbilityValues Calculate(string ability, string modifier, int power, float skill, float baseThrowPower = 18)
        {
            if (power < 0 || power > Progression.SorceryProgression.MaximumElementLevel) throw new ArgumentOutOfRangeException(nameof(power));
            var result = new AbilityValues();
            // The power parameter is a legacy wire/API placeholder; it never changes ability strength.
            if (ability == AbilityIds.Shift)
            {
                switch (modifier)
                {
                    case null: result.Range = 12; result.BaseCost = 8; break;
                    case ModifierIds.PassiveDefensiveShift: result.BaseReserve = 10; result.Cooldown = 22; break;
                    case ModifierIds.ActiveDefensiveShift: result.BaseCost = 6; result.AdditionalInvulnerability = 0.10f; break;
                    case ModifierIds.OffensiveShift: result.BaseCost = 4; result.DamageBonusPercent = 20; break;
                    case ModifierIds.AirShift: result.VerticalHeight = 6; break;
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
                        result.BaseDrain = 1; result.BaseCost = 7; result.Range = 22;
                        result.ThrowPower = baseThrowPower; result.ControlSpeedBonus = 0;
                        result.ControlAccelerationBonus = 0; break;
                    case ModifierIds.Recall: result.BaseReserve = 8; result.ReturnSpeed = 35; break;
                    case ModifierIds.WaterWard: result.BaseReserve = 17; break;
                    case ModifierIds.Impulse: result.BaseCost = 8; result.VelocityBonusPercent = 40; result.DamageBonusPercent = 25; break;
                    case ModifierIds.QuickThrow: result.BaseCost = 10; result.ThrowSpeed = 45; break;
                    case ModifierIds.Suspension: result.BaseReserve = 10; result.MaxSuspendedObjects = 3; break;
                    case ModifierIds.Push: result.BaseCost = 8; result.Range = CreatureForceRules.Range; result.Cooldown = CreatureForceRules.Cooldown; break;
                    case ModifierIds.Pull: result.BaseCost = 10; result.Range = CreatureForceRules.Range; result.Cooldown = CreatureForceRules.Cooldown; break;
                    default: throw new ArgumentException("Unknown Telekinesis modifier.", nameof(modifier));
                }
            }
            else if (ability == AbilityIds.Clairvoyance)
            {
                switch (modifier)
                {
                    case null: result.BaseCost = 2f; result.BaseDrain = 0.5f; result.Range = 30f; break;
                    case ModifierIds.CatsEye: result.BaseReserve = 6f; break;
                    case ModifierIds.Afterimage: result.Duration = AfterimageDuration; break;
                    default: throw new ArgumentException("Unknown Clairvoyance modifier.", nameof(modifier));
                }
            }
            else throw new ArgumentException("Unknown ability.", nameof(ability));
            var discount = SkillMultiplier(skill);
            result.Cost = result.BaseCost * discount;
            result.Drain = result.BaseDrain * discount;
            // Water Ward always occupies the full capacity, regardless of skill.
            result.Reserve = modifier == ModifierIds.WaterWard ? result.BaseReserve : result.BaseReserve * discount;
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
