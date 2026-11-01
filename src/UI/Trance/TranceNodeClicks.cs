namespace ReddeqsUtilitySorcery.UI
{
    // Node GameObjects are rebuilt after selection; keep the click pair on the screen.
    internal sealed class TranceNodeClicks
    {
        private const float Interval = 0.35f;
        private string ability, modifier;
        private float clickedAt;

        internal bool Register(string abilityId, string modifierId, int? slotId, float now)
        {
            if (abilityId == null || slotId.HasValue) { Reset(); return false; }
            if (ability == abilityId && modifier == modifierId && now >= clickedAt && now - clickedAt <= Interval)
            { Reset(); return true; }
            ability = abilityId; modifier = modifierId; clickedAt = now;
            return false;
        }

        internal void Reset() { ability = modifier = null; }
    }
}
