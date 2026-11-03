using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // The character's owner publishes progression through the same native ZDO
    // authority as modifier availability. RPCs never supply a distance or speed.
    internal static class TelekinesisPowerState
    {
        internal static bool Valid(int selected, int learned) => selected >= 0 && selected <= learned
            && learned <= Progression.SorceryProgression.MaximumElementLevel;

        internal static bool TryRead(ZDO character, out int power)
        {
            power = character.GetInt(SorceryZdoKeys.Telekinesis.Power, -1);
            return Valid(power, character.GetInt(SorceryZdoKeys.Telekinesis.LearnedLevel, -1));
        }

        internal static void Publish(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            var zdo = player.GetComponent<ZNetView>().GetZDO();
            var power = AbilityBalanceRuntime.Power(player, AbilityIds.Telekinesis);
            var learned = AbilityBalanceRuntime.LearnedLevel(player, AbilityIds.Telekinesis);
            var quickLearned = AbilityBalanceRuntime.LearnedLevel(player, AbilityIds.Telekinesis, ModifierIds.QuickThrow);
            if (zdo.GetInt(SorceryZdoKeys.Telekinesis.Power, -1) == power
                && zdo.GetInt(SorceryZdoKeys.Telekinesis.LearnedLevel, -1) == learned
                && zdo.GetInt(SorceryZdoKeys.Telekinesis.QuickThrowLearnedLevel, -1) == quickLearned) return;
            zdo.Set(SorceryZdoKeys.Telekinesis.Power, power);
            zdo.Set(SorceryZdoKeys.Telekinesis.LearnedLevel, learned);
            zdo.Set(SorceryZdoKeys.Telekinesis.QuickThrowLearnedLevel, quickLearned);
            ZDOMan.instance?.ForceSendZDO(zdo.m_uid);
        }
    }
}
