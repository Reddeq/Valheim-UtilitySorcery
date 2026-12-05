using System;
using UnityEngine;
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
        check(!DefensiveShiftRules.ActiveDestinationAllowed(0.01f, 0, 0.35f, 3), "geometric landing search still rejects an effectively stationary teleport");
        check(!DefensiveShiftRules.ActiveDestinationAllowed(float.NaN, 0, 0.35f, 3)
            && !DefensiveShiftRules.ActiveDestinationAllowed(float.PositiveInfinity, 0, 0.35f, 3), "invalid destination distances are rejected");
        check(!DefensiveShiftRules.ActiveDestinationAllowed(4, float.NaN, 0.35f, 3), "invalid destination heights are rejected");
        check(DefensiveShiftRules.SearchStep == 0.125f && DefensiveShiftRules.SearchAngle(1, false) == 15f
            && DefensiveShiftRules.SearchAngle(2, false) == -15f && DefensiveShiftRules.SearchAngle(7, true) == 180f,
            "confined escape searches short steps and deterministic angular alternatives");
        check(DefensiveShiftRules.HorizontalEscapeAllowed(0.25f * 0.25f)
            && !DefensiveShiftRules.HorizontalEscapeAllowed(0.1f * 0.1f),
            "defensive fallback permits a short horizontal escape but never a stationary lift");
        check(DefensiveShiftRules.ValidActiveRange(3f) && !DefensiveShiftRules.ValidActiveRange(float.NaN)
            && !DefensiveShiftRules.ValidActiveRange(float.PositiveInfinity) && !DefensiveShiftRules.ValidActiveRange(0f),
            "stationary fallback requires a valid configured search range");
        // A stationary activation must not dereference a teleport or player.
        check(DefensiveShiftController.ExecuteDefensiveMovement(false, null, null, Vector3.zero, Vector3.zero),
            "shared stationary defensive phase succeeds without calling teleport or changing physics");
        var window = new DefensiveDodgeClock();
        window.Begin();
        check(window.ConsumeQueuedDodge(0.1f) == 0f && window.Running,
            "defensive dodge discards repeated native requests while active");
        check(window.ConsumeQueuedDodge(0.3f) == 0f && !window.Running,
            "final defensive tick discards the queued second dodge instead of replaying it");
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
        foreach (var method in new[] { "UpdateDodge", "ClearActionQueue" })
            check(typeof(Player).GetMethod(method, members) != null, "native defensive dodge method exists: " + method);
        check(typeof(Character).GetMethod("RPC_Damage", members)?.GetParameters()[1].ParameterType == typeof(HitData),
            "incoming hit hook matches installed native HitData pipeline");
        var configFile = new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "DefensiveShiftBalance-" + Guid.NewGuid().ToString("N") + ".cfg"), false) { SaveOnConfigSet = false };
        var balance = new DefensiveShiftConfig(configFile);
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

