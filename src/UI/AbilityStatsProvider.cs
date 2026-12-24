using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Clairvoyance;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Equipment;

using ReddeqsUtilitySorcery.Skills;
using K = ReddeqsUtilitySorcery.Localization.SorceryLocalizationKeys.UI;

namespace ReddeqsUtilitySorcery.UI
{
    internal enum AbilityStatUnit { Concentration, ConcentrationPerSecond, Metres, Seconds, MetresPerSecond, PercentBonus, Count, MetresPerSecondSquared }

    internal readonly struct AbilityStat
    {
        internal readonly string Label, State, ValueFormat;
        internal readonly float Value;
        internal readonly AbilityStatUnit Unit;
        internal AbilityStat(string label, float value, AbilityStatUnit unit, string state = null, string valueFormat = null)
        { Label = label; Value = value; Unit = unit; State = state; ValueFormat = valueFormat; }
    }

    internal sealed class AbilityStats
    {
        internal static readonly AbilityStats Empty = new AbilityStats(null, Array.Empty<AbilityStat>());
        internal readonly float? SkillLevel;
        internal readonly IReadOnlyList<AbilityStat> Rows;
        internal AbilityStats(float? skillLevel, IReadOnlyList<AbilityStat> rows) { SkillLevel = skillLevel; Rows = rows; }
        internal bool SameAs(AbilityStats other)
        {
            if (other == null || SkillLevel != other.SkillLevel || Rows.Count != other.Rows.Count) return false;
            for (var i = 0; i < Rows.Count; i++)
            {
                var a = Rows[i]; var b = other.Rows[i];
                if (a.Label != b.Label || a.Value != b.Value || a.Unit != b.Unit || a.State != b.State || a.ValueFormat != b.ValueFormat) return false;
            }
            return true;
        }
    }

    // Reads live synchronized config and native skills. It never activates abilities,
    // recomputes food, or changes the published reservation state.
    internal sealed class AbilityStatsProvider
    {
        private readonly SkillService skills;
        private readonly ModConfig shift;
        private readonly DefensiveShiftConfig defense;
        private readonly OffensiveShiftConfig offense;
        private readonly TelekinesisConfig telekinesis;
        private readonly QuickThrowConfig quick;
        private readonly ImpulseConfig impulse;
        private readonly RecallConfig recall;
        private readonly SuspensionConfig suspension;
        private readonly CatsEyeReserve catsEye;

        internal AbilityStatsProvider(SkillService skills, ModConfig shift, DefensiveShiftConfig defense,
            OffensiveShiftConfig offense, TelekinesisConfig telekinesis, QuickThrowConfig quick,
            ImpulseConfig impulse, RecallConfig recall, SuspensionConfig suspension, CatsEyeReserve catsEye = null)
        {
            this.skills = skills; this.shift = shift; this.defense = defense; this.offense = offense;
            this.telekinesis = telekinesis; this.quick = quick; this.impulse = impulse;
            this.recall = recall; this.suspension = suspension;
            this.catsEye = catsEye;
        }

        internal AbilityStats Get(Player player, string ability, string modifier, int? previewPower = null)
        {
            // GetLevel's fallback zero is useful for casting but would be a fictional UI value here.
            if (!player || skills == null || player.GetSkills() == null
                || skills.GetSkillType(ability) == global::Skills.SkillType.None) return AbilityStats.Empty;
            string reserveState = null;
            float? reserved = null;
            var view = player.GetComponent<ZNetView>();
            if (view && view.IsValid())
            {
                var zdo = view.GetZDO();
                if (ability == AbilityIds.Shift && modifier == ModifierIds.PassiveDefensiveShift
                    && DefensiveShiftService.Current != null)
                {
                    var state = zdo.GetInt(SorceryZdoKeys.DefensiveShift.PassiveIndicator);
                    reserveState = ReserveState(state == (int)PassiveEffectState.Ready ? 2
                        : state == (int)PassiveEffectState.Unavailable ? 1 : 0);
                }
                else if (ability == AbilityIds.Telekinesis && modifier == ModifierIds.Recall && RecallService.Current != null)
                    reserveState = ReserveState(zdo.GetInt(SorceryZdoKeys.Recall.Indicator));
                else if (ability == AbilityIds.Telekinesis && modifier == ModifierIds.Suspension && SuspensionService.Current)
                    reserved = SuspensionService.Current.ReservedConcentration(player);
            }
            if (ability == AbilityIds.Telekinesis && modifier == ModifierIds.WaterWard)
                reserveState = ReserveState(WaterWard.Current?.StateFor(player) ?? 0);
            if (ability == AbilityIds.Clairvoyance && modifier == ModifierIds.CatsEye && catsEye != null)
                reserveState = ReserveState(catsEye.StateFor(player));
            return Calculate(ability, modifier, skills.GetLevel(player, ability), reserveState, reserved,
                previewPower ?? AbilityBalanceRuntime.Power(player, ability, modifier),
                AbilityBalanceRuntime.Power(player, AbilityIds.Shift),
                AbilityBalanceRuntime.Power(player, AbilityIds.Telekinesis));
        }

        // Separate from Player access so production calculations can be checked on real config instances.
        internal AbilityStats Calculate(string ability, string modifier, float level,
            string reserveState = null, float? reserved = null, int power = 0, int shiftPower = 0, int telekinesisPower = 0)
        {
            if (!TelekinesisBalance.Finite(level) || level < 0 || level > 100) return AbilityStats.Empty;
            var rows = new List<AbilityStat>();
            void Add(string label, float value, AbilityStatUnit unit, string state = null, string valueFormat = null)
            {
                if (TelekinesisBalance.Finite(value) && (value >= 0 || unit == AbilityStatUnit.PercentBonus))
                    rows.Add(new AbilityStat(label, value, unit, state, valueFormat));
            }
            if (!AbilityBalance.Supports(ability, modifier) || ability == AbilityIds.Shift && shift == null
                || ability == AbilityIds.Telekinesis && telekinesis == null) return AbilityStats.Empty;
            var values = modifier == ModifierIds.OffensiveShift ? AbilityBalance.Offensive(shiftPower, power, level)
                : AbilityBalance.Calculate(ability, modifier, power, level, telekinesis?.BaseThrowPower.Value ?? 18);
            if (ability == AbilityIds.Shift)
            {
                if (modifier == null && shift != null)
                {
                    Add(K.StatsCost, values.Cost, AbilityStatUnit.Concentration);
                    Add(K.StatsRange, values.Range, AbilityStatUnit.Metres);
                    if (shift.ShiftCooldown.Value > 0) Add(K.StatsCooldown, shift.ShiftCooldown.Value, AbilityStatUnit.Seconds);
                }
                else if (modifier == ModifierIds.AirShift)
                    Add(K.StatsVerticalShiftHeight, values.VerticalHeight, AbilityStatUnit.Metres);
                else if (modifier == ModifierIds.ActiveDefensiveShift && defense != null)
                {
                    Add(K.StatsCost, values.Cost, AbilityStatUnit.Concentration);
                    Add(K.StatsAdditionalInvulnerability, values.AdditionalInvulnerability, AbilityStatUnit.Seconds);
                }
                else if (modifier == ModifierIds.PassiveDefensiveShift && defense != null)
                {
                    Add(K.StatsReserve, values.Reserve, AbilityStatUnit.Concentration, reserveState);
                    Add(K.StatsCooldown, values.Cooldown, AbilityStatUnit.Seconds);
                }
                else if (modifier == ModifierIds.OffensiveShift && offense != null)
                {
                    Add(K.StatsCost, values.Cost, AbilityStatUnit.Concentration);
                    Add(K.StatsRange, values.Range, AbilityStatUnit.Metres);
                    Add(K.StatsDamageBonus, values.DamageBonusPercent, AbilityStatUnit.PercentBonus);
                }
            }
            else if (ability == AbilityIds.Telekinesis)
            {
                if (modifier == null && telekinesis != null)
                {
                    Add(K.StatsDrain, values.Drain, AbilityStatUnit.ConcentrationPerSecond);
                    Add(K.StatsCaptureHoldRange, values.Range, AbilityStatUnit.Metres);
                    Add(K.StatsThrowCost, values.Cost, AbilityStatUnit.Concentration);
                }
                else if (modifier == ModifierIds.QuickThrow && quick != null)
                {
                    Add(K.StatsCost, values.Cost, AbilityStatUnit.Concentration);
                }
                else if (modifier == ModifierIds.Impulse && impulse != null)
                {
                    Add(K.StatsCost, values.Cost, AbilityStatUnit.Concentration);
                    Add(K.StatsSpeedBonus, values.VelocityBonusPercent, AbilityStatUnit.PercentBonus);
                    Add(K.StatsDirectDamageBonus, values.DamageBonusPercent, AbilityStatUnit.PercentBonus);
                }
                else if (modifier == ModifierIds.Push || modifier == ModifierIds.Pull)
                {
                    Add(K.StatsCost, values.Cost, AbilityStatUnit.Concentration, valueFormat: K.StatsMassCost);
                    Add(K.StatsRange, values.Range, AbilityStatUnit.Metres);
                    Add(K.StatsCooldown, values.Cooldown, AbilityStatUnit.Seconds);
                }
                else if (modifier == ModifierIds.WaterWard)
                    Add(K.StatsReserve, values.Reserve, AbilityStatUnit.Concentration, reserveState);
                else if (modifier == ModifierIds.Recall && recall != null)
                {
                    Add(K.StatsReserve, values.Reserve, AbilityStatUnit.Concentration, reserveState);
                }
                else if (modifier == ModifierIds.Suspension && suspension != null)
                {
                    Add(K.StatsReservePerObject, values.Reserve, AbilityStatUnit.Concentration);
                    Add(K.StatsMaxSuspended, values.MaxSuspendedObjects, AbilityStatUnit.Count);
                }
            }
            else if (ability == AbilityIds.Clairvoyance && modifier == ModifierIds.Afterimage)
                Add(K.StatsDuration, values.Duration, AbilityStatUnit.Seconds);
            else if (ability == AbilityIds.Clairvoyance && modifier == null)
            {
                Add(K.StatsCost, values.Cost, AbilityStatUnit.Concentration);
                Add(K.StatsDrain, values.Drain, AbilityStatUnit.ConcentrationPerSecond);
            }
            else if (ability == AbilityIds.Clairvoyance && modifier == ModifierIds.CatsEye)
                Add(K.StatsReserve, values.Reserve, AbilityStatUnit.Concentration, reserveState);
            return rows.Count == 0 ? AbilityStats.Empty : new AbilityStats(level, rows.ToArray());
        }

        private static bool Valid(float value) => TelekinesisBalance.Finite(value) && value >= 0;

        // The two existing publishers encode disabled / insufficient maximum / reserved.
        internal static string ReserveState(int state) => state == 2 ? K.StatsReserveActive
            : state == 1 ? K.StatsReserveUnavailable : K.StatsReserveInactive;
    }
}
