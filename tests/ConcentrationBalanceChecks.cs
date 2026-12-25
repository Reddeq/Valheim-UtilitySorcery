using System;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;

internal static class ConcentrationBalanceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;
        foreach (var skill in new[] { 0f, 25, 50, 75, 100 })
        foreach (var power in new[] { 0, 1, 9, 10, 11, 19, 20, 50, 99, 100 })
        {
            var d = 1 - 0.002f * skill;
            var shift = AbilityBalance.Calculate(AbilityIds.Shift, null, power, skill);
            check(shift.Range == 12 && shift.BaseCost == 8 && Near(shift.Cost, 8*d), "Fixed Shift distance/cost " + (skill,power));
            var air = AbilityBalance.Calculate(AbilityIds.Shift, ModifierIds.AirShift, power, skill);
            check(air.VerticalHeight == 6 && air.Cost == 0, "Fixed Air Shift " + (skill,power));
            var passive = AbilityBalance.Calculate(AbilityIds.Shift, ModifierIds.PassiveDefensiveShift, power, skill);
            check(passive.BaseReserve == 10 && Near(passive.Reserve, 10*d) && passive.Cooldown == 22, "Fixed passive Shift " + (skill,power));
            var active = AbilityBalance.Calculate(AbilityIds.Shift, ModifierIds.ActiveDefensiveShift, power, skill);
            check(Near(active.Cost, 6*d) && Near(active.AdditionalInvulnerability, .1f), "Fixed active Shift " + (skill,power));
            var offensive = AbilityBalance.Offensive(0, power, skill);
            check(offensive.Range == 12 && offensive.DamageBonusPercent == 20 && offensive.BaseCost == 12
                && Near(offensive.Cost, 12*d), "Offensive Shift cost discounted once " + (skill,power));
            var tele = AbilityBalance.Calculate(AbilityIds.Telekinesis, null, power, skill);
            check(Near(tele.Drain, d) && Near(tele.Cost, 7*d) && tele.Range == 22 && tele.ThrowPower == 18,
                "Telekinesis fixed physics with native skill discount " + (skill,power));
            var recall = AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.Recall, power, skill);
            check(recall.ReturnSpeed == 35 && Near(recall.Reserve, 8*d), "Fixed Recall " + (skill,power));
            var impulse = AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.Impulse, power, skill);
            check(impulse.VelocityBonusPercent == 40 && impulse.DamageBonusPercent == 25 && Near(impulse.Cost, 8*d),
                "Fixed Impulse " + (skill,power));
            var quick = AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.QuickThrow, power, skill);
            check(quick.ThrowSpeed == 45 && Near(quick.Cost, 10*d), "Fixed Quick Throw " + (skill,power));
            var suspension = AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.Suspension, power, skill);
            check(suspension.MaxSuspendedObjects == 3 && Near(suspension.Reserve, 10*d), "Fixed Suspension " + (skill,power));
        }
        foreach (var invalid in new[] { -1, 101, 10000 })
        {
            var rejected=false;
            try { AbilityBalance.Calculate(AbilityIds.Shift,null,invalid,0); } catch (ArgumentOutOfRangeException) { rejected=true; }
            check(rejected,"Legacy wire power envelope rejects malformed requests");
        }
        check(AbilityBalance.SkillMultiplier(-10)==1 && Near(AbilityBalance.SkillMultiplier(110),.8f),
            "Native skills retain 0-20% Concentration cost discount");
    }
}
