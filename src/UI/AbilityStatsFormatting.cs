using System;
using System.Globalization;
using ReddeqsUtilitySorcery.Localization;
using K = ReddeqsUtilitySorcery.Localization.SorceryLocalizationKeys.UI;

namespace ReddeqsUtilitySorcery.UI
{
    internal static class AbilityStatsFormatting
    {
        internal static string Number(float value, CultureInfo culture, bool signed = false)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
            var magnitude = Math.Abs(value);
            // Keep normal rows short, but never turn a meaningful nonzero stat into zero.
            var number = value.ToString(magnitude > 0 && magnitude < 0.01f ? "G2" : "0.##", culture);
            return signed && value > 0 ? "+" + number : number;
        }
        internal static string Value(AbilityStat row)
        {
            var number = Number(row.Value, CultureInfo.CurrentCulture, row.Unit == AbilityStatUnit.PercentBonus);
            // Rune colors already communicate availability; the numeric value needs no status suffix.
            var value = SorceryLocalization.Format(UnitToken(row.Unit), number);
            return string.IsNullOrEmpty(row.ValueFormat) ? value : SorceryLocalization.Format(row.ValueFormat, value);
        }
        internal static string UnitToken(AbilityStatUnit unit)
        {
            switch (unit)
            {
                case AbilityStatUnit.Concentration: return K.StatsUnitConcentration;
                case AbilityStatUnit.ConcentrationPerSecond: return K.StatsUnitConcentrationPerSecond;
                case AbilityStatUnit.Count: return K.StatsUnitCount;
                case AbilityStatUnit.Metres: return K.StatsUnitMetres;
                case AbilityStatUnit.Seconds: return K.StatsUnitSeconds;
                case AbilityStatUnit.MetresPerSecond: return K.StatsUnitSpeed;
                case AbilityStatUnit.MetresPerSecondSquared: return K.StatsUnitAcceleration;
                case AbilityStatUnit.PercentBonus: return K.StatsUnitPercent;
                default: throw new ArgumentOutOfRangeException(nameof(unit));
            }
        }
    }
}
