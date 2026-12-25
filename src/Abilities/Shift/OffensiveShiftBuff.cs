using ReddeqsUtilitySorcery.Localization;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal sealed class OffensiveShiftBuff : StatusEffect
    {
        internal float BonusPercent;
        public override string GetTooltipString() => SorceryLocalization.Format(
            SorceryLocalizationKeys.Effects.OffensiveShiftBuffDescription, BonusPercent, m_ttl);
    }
}
