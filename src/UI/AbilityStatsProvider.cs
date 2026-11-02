using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Equipment;

using ReddeqsUtilitySorcery.Skills;
using K = ReddeqsUtilitySorcery.Localization.SorceryLocalizationKeys.UI;

namespace ReddeqsUtilitySorcery.UI
{
    internal enum AbilityStatUnit { Eitr, EitrPerSecond, Metres, Seconds, MetresPerSecond, PercentBonus }

    internal readonly struct AbilityStat
    {
        internal readonly string Label, State;
        internal readonly float Value;
        internal readonly AbilityStatUnit Unit;
        internal AbilityStat(string label, float value, AbilityStatUnit unit, string state = null)
        { Label = label; Value = value; Unit = unit; State = state; }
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
                if (a.Label != b.Label || a.Value != b.Value || a.Unit != b.Unit || a.State != b.State) return false;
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

        internal AbilityStatsProvider(SkillService skills, ModConfig shift, DefensiveShiftConfig defense,
            OffensiveShiftConfig offense, TelekinesisConfig telekinesis, QuickThrowConfig quick,
            ImpulseConfig impulse, RecallConfig recall, SuspensionConfig suspension)
        {
            this.skills = skills; this.shift = shift; this.defense = defense; this.offense = offense;
            this.telekinesis = telekinesis; this.quick = quick; this.impulse = impulse;
            this.recall = recall; this.suspension = suspension;
        }

        internal AbilityStats Get(Player player, string ability, string modifier)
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
                    reserved = SuspensionService.Current.ReservedEitr(player);
            }
            return Calculate(ability, modifier, skills.GetLevel(player, ability), Game.m_eitrRate, reserveState, reserved);
        }

        // Separate from Player access so production calculations can be checked on real config instances.
        internal AbilityStats Calculate(string ability, string modifier, float level, float eitrRate,
            string reserveState = null, float? reserved = null)
        {
            if (!TelekinesisBalance.Finite(level) || level < 0 || level > 100) return AbilityStats.Empty;
            var rows = new List<AbilityStat>();
            void Add(string label, float value, AbilityStatUnit unit, string state = null)
            {
                if (TelekinesisBalance.Finite(value) && (value >= 0 || unit == AbilityStatUnit.PercentBonus))
                    rows.Add(new AbilityStat(label, value, unit, state));
            }
            void Cost(string label, float value) => Add(label,
                TelekinesisBalance.Finite(eitrRate) && eitrRate >= 0 ? value * eitrRate : float.NaN, AbilityStatUnit.Eitr);
            if (ability == AbilityIds.Shift)
            {
                if (modifier == null && shift != null)
                {
                    if (Valid(shift.ShiftBaseEitrCost.Value) && Valid(shift.ShiftMinEitrCost.Value))
                        Cost(K.StatsCost, shift.ShiftCost(level));
                    if (Valid(shift.ShiftBaseDistance.Value) && Valid(shift.ShiftMaxDistance.Value))
                        Add(K.StatsRange, shift.ShiftRange(level), AbilityStatUnit.Metres);
                    if (shift.ShiftCooldown.Value > 0) Add(K.StatsCooldown, shift.ShiftCooldown.Value, AbilityStatUnit.Seconds);
                }
                else if (modifier == ModifierIds.ActiveDefensiveShift && defense != null)
                {
                    Add(K.StatsCost, defense.ActiveCost(level), AbilityStatUnit.Eitr); // Exact owner debit, no world rate.
                }
                else if (modifier == ModifierIds.PassiveDefensiveShift && defense != null)
                {
                    Add(K.StatsReserve, defense.PassiveDefensiveShiftEitrReserve.Value, AbilityStatUnit.Eitr, reserveState);

                    if (defense.PassiveCooldown(level) > 0) Add(K.StatsCooldown, defense.PassiveCooldown(level), AbilityStatUnit.Seconds);
                }
                else if (modifier == ModifierIds.OffensiveShift && offense != null)
                {
                    if (Valid(offense.DamageBonusAtSkill0.Value) && Valid(offense.DamageBonusAtSkill100.Value))
                        Add(K.StatsDamageBonus, offense.Bonus(level), AbilityStatUnit.PercentBonus);
                }
            }
            else if (ability == AbilityIds.Telekinesis)
            {
                if (modifier == null && telekinesis != null)
                {
                    Add(K.StatsDrain, TelekinesisBalance.Finite(eitrRate) && eitrRate >= 0
                        ? telekinesis.Cost(level) * eitrRate : float.NaN, AbilityStatUnit.EitrPerSecond);
                    Add(K.StatsCaptureHoldRange, telekinesis.Range(level), AbilityStatUnit.Metres);
                    Cost(K.StatsThrowCost, telekinesis.ThrowCost(level));
                }
                else if (modifier == ModifierIds.QuickThrow && quick != null)
                {
                    Add(K.StatsCost, QuickThrowSelection.ActualCost(quick.Cost(level), eitrRate), AbilityStatUnit.Eitr);
                    Add(K.StatsThrowPower, quick.Power(level), AbilityStatUnit.MetresPerSecond);
                    Add(K.StatsSpeedLimit, quick.MaximumLaunchSpeed.Value, AbilityStatUnit.MetresPerSecond);
                }
                else if (modifier == ModifierIds.Impulse && impulse != null)
                {
                    Cost(K.StatsCost, impulse.Cost(level));
                    Add(K.StatsSpeedBonus, (impulse.Velocity(level) - 1) * 100, AbilityStatUnit.PercentBonus);
                    Add(K.StatsDirectDamageBonus, (impulse.DamageMultiplier(level) - 1) * 100, AbilityStatUnit.PercentBonus);
                }
                else if (modifier == ModifierIds.Recall && recall != null)
                {
                    Add(K.StatsReserve, recall.EitrReserve.Value, AbilityStatUnit.Eitr, reserveState);
                    Add(K.StatsReturnSpeed, recall.Speed(level), AbilityStatUnit.MetresPerSecond);
                }
                else if (modifier == ModifierIds.Suspension && suspension != null)
                {
                    Add(K.StatsReservePerObject, suspension.EitrReservePerObject.Value, AbilityStatUnit.Eitr);
                    if (reserved.HasValue) Add(K.StatsActiveReserve, reserved.Value, AbilityStatUnit.Eitr);
                    if (telekinesis != null) Add(K.StatsRange, telekinesis.Range(level), AbilityStatUnit.Metres);
                }
            }
            return rows.Count == 0 ? AbilityStats.Empty : new AbilityStats(level, rows.ToArray());
        }

        private static bool Valid(float value) => TelekinesisBalance.Finite(value) && value >= 0;

        // The two existing publishers encode disabled / insufficient maximum / reserved.
        internal static string ReserveState(int state) => state == 2 ? K.StatsReserveActive
            : state == 1 ? K.StatsReserveUnavailable : K.StatsReserveInactive;
    }
}
