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
        check(quick.SkillGain.Value == 1 && impulse.SkillGain.Value == 1 && recall.SkillGain.Value == 1,
            "each Telekinesis modifier grants one native XP by default");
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
