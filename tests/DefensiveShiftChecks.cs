using System;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Progression;

internal static class DefensiveShiftChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(DefensiveShiftRules.ActiveDestinationAllowed(1.5f * 1.5f, 0, 0.35f, 3),
            "active defense accepts a shorter safe landing instead of demanding exactly two metres");
        check(DefensiveShiftRules.ActiveDestinationAllowed(9, 0, 0.35f, 3), "active defense accepts the three-metre boundary");
        check(!DefensiveShiftRules.ActiveDestinationAllowed(9.01f, 0, 0.35f, 3), "active defense rejects actual travel beyond three metres");
        check(DefensiveShiftRules.ActiveDestinationAllowed(4, 1, 0.35f, 3)
            && DefensiveShiftRules.ActiveDestinationAllowed(4, -1, 0.35f, 3), "active landing permits one metre above or below the source");
        check(!DefensiveShiftRules.ActiveDestinationAllowed(4, 1.001f, 0.35f, 3)
            && !DefensiveShiftRules.ActiveDestinationAllowed(4, -1.001f, 0.35f, 3), "active landing rejects an excessive height change");
        check(!DefensiveShiftRules.ActiveDestinationAllowed(0.01f, 0, 0.35f, 3), "active search cannot spend Eitr for an effectively stationary result");
        check(!DefensiveShiftRules.ActiveDestinationAllowed(float.NaN, 0, 0.35f, 3)
            && !DefensiveShiftRules.ActiveDestinationAllowed(float.PositiveInfinity, 0, 0.35f, 3), "invalid destination distances are rejected");
        check(!DefensiveShiftRules.ActiveDestinationAllowed(4, float.NaN, 0.35f, 3), "invalid destination heights are rejected");
        var window = new DefensiveDodgeClock();
        for (var attempt = 0; attempt < 20; attempt++)
        {
            window.Begin();
            window.Tick(0.34f);
            var protectedBeforeDeadline = window.Invincible;
            window.Tick(0.02f);
            check(protectedBeforeDeadline && !window.Invincible && !window.Running,
                "fixed defensive protection expires and can repeat: " + (attempt + 1));
        }
        window.Begin();
        check(window.RemainingImmunity == 0.35f, "successful defensive shift starts exactly 0.35 seconds of protection");
        window.Tick(0.35f);
        check(!window.Invincible && window.RemainingImmunity == 0, "protection ends at the duration boundary");
        window.Begin();
        window.Tick(5);
        check(!window.Running && window.RemainingImmunity == 0, "a delayed frame cannot leave protection active or negative");
        window.Begin(); window.Cancel();
        check(!window.Invincible && window.RemainingImmunity == 0, "lifecycle cancellation clears protection");
        window.Begin(); window.Tick(float.NaN);
        check(!window.Running, "invalid frame timing cancels protection safely");
        window.Begin();
        check(window.Invincible && window.RemainingImmunity == 0.35f, "invalid timing cannot disable the next activation");
        const System.Reflection.BindingFlags members = System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        foreach (var field in new[] { "m_queuedDodgeTimer", "m_queuedDodgeDir", "m_dodgeInvincibleCached" })
            check(typeof(Player).GetField(field, members) != null, "native defensive dodge field exists: " + field);
        foreach (var method in new[] { "UpdateDodge", "RPC_UseEitr", "ClearActionQueue" })
            check(typeof(Player).GetMethod(method, members) != null, "native defensive dodge method exists: " + method);
        check(typeof(Character).GetMethod("RPC_Damage", members)?.GetParameters()[1].ParameterType == typeof(HitData),
            "incoming hit hook matches installed native HitData pipeline");
        check(DefensiveShiftRules.Interpolate(0, 10, 5) == 10
            && DefensiveShiftRules.Interpolate(50, 10, 5) == 7.5f
            && DefensiveShiftRules.Interpolate(100, 10, 5) == 5, "defensive dodge Eitr endpoints and fractional midpoint");
        check(DefensiveShiftRules.Interpolate(-20, 20, 10) == 20
            && DefensiveShiftRules.Interpolate(50, 20, 10) == 15
            && DefensiveShiftRules.Interpolate(150, 20, 10) == 10, "cooldown interpolation clamps native skill to 0..100");
        var configFile = new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "DefensiveShiftBalance-" + Guid.NewGuid().ToString("N") + ".cfg"), false) { SaveOnConfigSet = false };
        var balance = new DefensiveShiftConfig(configFile);
        foreach (var sample in new[] { (0f, 20f), (25f, 17.5f), (50f, 15f), (75f, 12.5f), (100f, 10f) })
            check(balance.PassiveCooldown(sample.Item1) == 30
                && balance.PassiveDefensiveShiftEitrReserve.Value == 20, "production passive defaults at skill " + sample.Item1);
        balance.PassiveDefensiveShiftCooldownMinSkill.Value = 40;
        balance.PassiveDefensiveShiftCooldownMaxSkill.Value = 20;
        check(balance.PassiveCooldown(50) == 30, "legacy skill endpoints cannot change power-one passive cooldown");
        check(DefensiveShiftRules.AvailableMaximum(19, 20, true) == 19
            && DefensiveShiftRules.AvailableMaximum(20, 20, true) == 0
            && DefensiveShiftRules.AvailableMaximum(35, 20, true) == 15, "fixed reserve supports insufficient, exact and food-bonus maxima");
        check(DefensiveShiftRules.AvailableMaximum(100, 30, true) == 70
            && DefensiveShiftRules.AvailableMaximum(100, 20, true) == 80, "reservation uses unreserved maximum and current skill");
        check(DefensiveShiftRules.AvailableMaximum(20, 30, true) == 20
            && DefensiveShiftRules.AvailableMaximum(100, 30, false) == 100
            && DefensiveShiftRules.AvailableMaximum(30, 30, true) == 0, "insufficient maximum suspends reserve, deselection restores and exact reserve is valid");
        var data = new PlayerSorceryData { version = 3 };
        SorceryProgression.FirstAwakening(data);
        check(!SorceryProgression.LearnModifier(data, "shift", "activeDefensiveShift"), "defensive modifiers cannot precede learning Shift");
        SorceryProgression.Learn(data, "shift");
        SorceryProgression.Assign(data, 1, "shift");
        SorceryProgression.LearnModifier(data, "shift", "airShift");
        SorceryProgression.SetParameter(data, "shift", "airShift", true);
        check(SorceryProgression.LearnModifier(data, "shift", "activeDefensiveShift")
            && !SorceryProgression.ModifierLearned(data, "shift", "passiveDefensiveShift"), "active and passive unlock independently");
        check(!SorceryProgression.LearnModifier(data, "shift", "activeDefensiveShift"), "repeat defensive unlock rejected");
        SorceryProgression.LearnModifier(data, "shift", "passiveDefensiveShift");
        SorceryProgression.SetParameter(data, "shift", "activeDefensiveShift", true);
        SorceryProgression.SetParameter(data, "shift", "passiveDefensiveShift", true);
        data.passiveDefensiveShiftCooldownWorld = 42;
        data.passiveDefensiveShiftCooldownUntil = 63800000001.5;
        var copy = SorceryDataCodec.Copy(data);
        check(SorceryProgression.Parameter(copy, "shift", "activeDefensiveShift")
            && SorceryProgression.Parameter(copy, "shift", "passiveDefensiveShift")
            && SorceryProgression.Parameter(copy, "shift", "airShift")
            && copy.slots.Count == 1 && SorceryProgression.Selected(copy) == "shift", "all Shift modifiers survive production serialization without manufacturing slots");
        check(copy.passiveDefensiveShiftCooldownWorld == 42 && copy.passiveDefensiveShiftCooldownUntil == data.passiveDefensiveShiftCooldownUntil,
            "same-world cooldown survives production serialization");
        SorceryProgression.RevokeModifier(copy, "shift", "activeDefensiveShift");
        check(!SorceryProgression.Parameter(copy, "shift", "activeDefensiveShift")
            && SorceryProgression.Parameter(copy, "shift", "passiveDefensiveShift")
            && SorceryProgression.Parameter(copy, "shift", "airShift"), "revoking active defense preserves passive and Air Shift");
        var legacy = SorceryDataCodec.Serialize(data).Replace("\"passiveDefensiveShiftCooldownWorld\":42,", "")
            .Replace("\"passiveDefensiveShiftCooldownUntil\":63800000001.5,", "");
        var restored = SorceryDataCodec.Deserialize(legacy, out _);
        check(restored.passiveDefensiveShiftCooldownUntil == 0 && restored.passiveDefensiveShiftCooldownWorld == 0
            && SorceryProgression.Parameter(restored, "shift", "airShift"), "old v3 without cooldown fields retains progression");
    }
}

