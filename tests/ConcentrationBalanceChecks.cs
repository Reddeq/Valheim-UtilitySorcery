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
            var n = power; var discount = 1 - 0.002f * skill;
            var shift = AbilityBalance.Calculate(AbilityIds.Shift, null, power, skill);
            check(shift.Range == 5 + 0.5f * n && shift.BaseCost == 5 + n && Near(shift.Cost, (5 + n) * discount), "Balance: Shift " + (skill, power));
            var air = AbilityBalance.Calculate(AbilityIds.Shift, ModifierIds.AirShift, power, skill);
            check(Near(air.VerticalHeight, 3 + 0.12f * power) && air.Cost == 0 && air.Reserve == 0 && air.Cooldown == 0,
                "Balance: Air Shift height follows power with no separate price, reserve or cooldown " + (skill, power));
            var passive = AbilityBalance.Calculate(AbilityIds.Shift, ModifierIds.PassiveDefensiveShift, power, skill);
            check(passive.BaseReserve == 10 + n && Near(passive.Reserve, (10 + n) * discount)
                && Near(passive.Cooldown, Math.Max(0, 30 - 0.2f * n)), "Balance: passive reserve / cooldown " + (skill, power));
            var active = AbilityBalance.Calculate(AbilityIds.Shift, ModifierIds.ActiveDefensiveShift, power, skill);
            check(Near(active.Cost, (5 + n) * discount) && Near(active.AdditionalInvulnerability, 0.01f * n), "Balance: additional immunity starts at zero " + (skill, power));
            var offensive = AbilityBalance.Offensive(2, power, skill);
            check(offensive.Range == 6 && offensive.DamageBonusPercent == 1 + power && offensive.BaseCost == 8 + power
                && Near(offensive.Cost, (8 + power) * discount), "Balance: offensive combined cost discounted once " + (skill, power));
            var tele = AbilityBalance.Calculate(AbilityIds.Telekinesis, null, power, skill);
            check(Near(tele.Drain, (1 + 0.1f * n) * discount) && Near(tele.Cost, (5 + n) * discount), "Balance: hold and ordinary throw " + (skill, power));
            check(Near(tele.Range, 15 + 0.2f * power) && tele.ThrowPower == 18 + power,
                "Balance: Telekinesis range and reference-mass impulse ignore skill " + (skill, power));
            var recall = AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.Recall, power, skill);
            check(recall.ReturnSpeed == 10 + n && Near(recall.Reserve, (10 + n) * discount), "Balance: Recall skill affects reserve only " + (skill, power));
            var impulse = AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.Impulse, power, skill);
            check(impulse.VelocityBonusPercent == 5 + n && impulse.DamageBonusPercent == 5 + n && Near(impulse.Cost, (5 + n) * discount), "Balance: Impulse percentage points " + (skill, power));
            var quick = AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.QuickThrow, power, skill);
            check(quick.ThrowSpeed == 30 + n && Near(quick.Cost, (5 + n) * discount), "Balance: Quick Throw independent cost / speed " + (skill, power));
            var suspension = AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.Suspension, power, skill);
            check(suspension.MaxSuspendedObjects == 1 + n / 10 && Near(suspension.Reserve, 20 * discount), "Balance: Suspension ten acquired levels / per-object reserve " + (skill, power));
        }
        check(AbilityBalance.Calculate(AbilityIds.Shift, ModifierIds.PassiveDefensiveShift, 100, 100).Cooldown == 10,
            "Balance: maximum power cooldown is ten seconds");
        foreach (var invalid in new[] { -1, 101, 10000 })
        {
            var rejected = false;
            try { AbilityBalance.Calculate(AbilityIds.Shift, null, invalid, 0); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            check(rejected, "Balance: power outside 0-100 rejected");
        }
        check(AbilityBalance.SkillMultiplier(-10) == 1 && Near(AbilityBalance.SkillMultiplier(110), 0.8f), "Balance: skill clamped to native 0-100");
    }
}
