using System;
using System.IO;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;

internal static class TelekinesisModifierBalanceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), "SorceryBalance-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            { SaveOnConfigSet = false };
        var quick = new QuickThrowConfig(file);
        var impulse = new ImpulseConfig(file);
        var recall = new RecallConfig(file);
        foreach (var level in new[] { -10f, 0f, 25f, 50f, 75f, 100f, 110f })
        {
            var t = Math.Clamp(level, 0, 100) / 100;
            check(quick.Cost(level) == 20 - 10 * t && quick.Power(level) == 40 + 40 * t,
                "Quick Throw production cost/power scale at skill " + level);
            check(impulse.Cost(level) == 10 - 5 * t && impulse.Velocity(level) == 1.5f + 0.25f * t
                && Math.Abs(impulse.DamageMultiplier(level) - (1.2f + 0.3f * t)) < 0.00001f,
                "Impulse production cost/velocity/damage scale at skill " + level);
            check(recall.Speed(level) == 25 + 25 * t, "Recall production return speed scales at skill " + level);
        }
        check(quick.SkillGain.Value == 1 && impulse.SkillGain.Value == 1 && recall.SkillGain.Value == 1,
            "each Telekinesis modifier grants one native XP by default");
        check(quick.MaximumLaunchSpeed.Value >= quick.Power(100)
            && TelekinesisThrowMath.ImpulseVelocity(UnityEngine.Vector3.zero, UnityEngine.Vector3.forward,
                quick.Power(100), quick.MaximumLaunchSpeed.Value).magnitude == 80,
            "Quick Throw speed limit permits full skill-100 impulse at reference mass");
        quick.EitrCostAtSkill100.Value = 6;
        impulse.VelocityAtSkill100.Value = 2;
        recall.ReturnSpeedAtSkill100.Value = 75;
        check(quick.Cost(50) == 13 && impulse.Velocity(50) == 1.75f && recall.Speed(50) == 50,
            "modifier interpolation reads live configured endpoints");
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "ReddeqsUtilitySorcery.csproj"))) directory = directory.Parent;
        var root = directory?.FullName ?? throw new InvalidOperationException("Repository missing");
        var flight = File.ReadAllText(Path.Combine(root, "src/Abilities/Telekinesis/RecallFlight.cs"));
        check(flight.IndexOf("if (recovered)", StringComparison.Ordinal) < flight.IndexOf("skills.AddExperience", StringComparison.Ordinal)
            && flight.Contains("if (!shot.RecoveryAwarded)")
            && flight.IndexOf("shot.RecoveryAwarded = true;", StringComparison.Ordinal) < flight.IndexOf("skills.AddExperience", StringComparison.Ordinal),
            "Recall successful inventory transfer and per-shot receipt guard XP despite world-item destruction callbacks");
        var enhancement = File.ReadAllText(Path.Combine(root, "src/Abilities/Telekinesis/ImpulseService.cs"));
        check(enhancement.IndexOf("if (committed)", StringComparison.Ordinal) < enhancement.IndexOf("skills.AddExperience", StringComparison.Ordinal)
            && enhancement.Contains("if (state.Applied || zdo.GetBool(SorceryZdoKeys.Impulse.Applied)) return;"),
            "Impulse XP follows committed enhancement protected by existing projectile receipt");
    }
}
