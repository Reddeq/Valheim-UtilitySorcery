using System;
using System.IO;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;

internal static class TelekinesisModifierBalanceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(Math.Abs(CreatureForceRules.Distance(false, 10) - 6) < .001f && Math.Abs(CreatureForceRules.Distance(true, 10) - 12) < .001f,
            "Creature force maximum distances at reference mass");
        check(Math.Abs(CreatureForceRules.Distance(false, 40) - 4.24264f) < .001f && CreatureForceRules.Distance(true, 0) == 0
            && CreatureForceRules.Distance(false, float.NaN) == 0 && CreatureForceRules.Distance(true, float.PositiveInfinity) == 0,
            "Creature force mass resistance and invalid mass rejection");
        check(CreatureForceRules.PullTravel(1, 12) == 0 && CreatureForceRules.PullTravel(5, 12) == 3
            && CreatureForceRules.PullTravel(22, 12) == 12, "Pull stops at minimum separation and respects mass cap");
        check(CreatureForceRules.Cooldown == 3 && CreatureForceRules.TargetImmunity == 8, "Shared creature force timing");
        var push = ReddeqsUtilitySorcery.Abilities.AbilityBalance.Calculate("telekinesis", "push", 0, 100);
        var pull = ReddeqsUtilitySorcery.Abilities.AbilityBalance.Calculate("telekinesis", "pull", 100, 100);
        check(Math.Abs(push.Cost - 6.4f) < .001f && Math.Abs(pull.Cost - 8) < .001f, "Creature force reference costs and native skill discount");
        check(Math.Abs(CreatureForceRules.Cost(8, 1) - 4) < .001f
            && Math.Abs(CreatureForceRules.Cost(8, 5) - 6.06287f) < .001f
            && Math.Abs(CreatureForceRules.Cost(10, 10) - 10) < .001f
            && Math.Abs(CreatureForceRules.Cost(8, 50) - 15.22923f) < .001f
            && Math.Abs(CreatureForceRules.Cost(10, 200) - 33.14454f) < .001f,
            "Creature force mass-scaled costs for light, reference and heavy targets");
        check(CreatureForceRules.Cost(8, 1000) == 32 && CreatureForceRules.Cost(10, 1000) == 40
            && Math.Abs(CreatureForceRules.Cost(push.Cost, 1000) - 25.6f) < .001f
            && CreatureForceRules.Cost(pull.Cost, 1000) == 32,
            "Creature force cap is 32/40 before the existing skill discount");
        check(CreatureForceRules.CostMultiplier(0) == 0 && CreatureForceRules.CostMultiplier(float.NaN) == 0
            && CreatureForceRules.CostMultiplier(float.PositiveInfinity) == 0
            && CreatureForceRules.SameMass(50, 50) && !CreatureForceRules.SameMass(5, 50)
            && !CreatureForceRules.SameMass(float.NaN, 50) && !CreatureForceRules.SameMass(0, 0),
            "Creature force rejects invalid and inconsistent mass snapshots");
        check(CreatureForceRules.TrainingDummy("TrainingDummy") && CreatureForceRules.TrainingDummy("piece_TrainingDummy")
            && !CreatureForceRules.TrainingDummy("Frysling") && !CreatureForceRules.TrainingDummy("TheHive"),
            "Creature force excludes the two dummy prefabs without excluding their faction");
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
        var force = File.ReadAllText(Path.Combine(root, "src/Abilities/Telekinesis/CreatureForceService.cs"));
        check(force.Contains("var cost = Cost(player, pull, mass);")
            && force.Contains("CanSpend(player, Cost(player, false, mass))")
            && force.Contains("CanSpend(player, Cost(player, true, mass))")
            && force.Contains("p.Write(mass);")
            && force.Contains("CreatureForceRules.SameMass(paidMass, body.mass)")
            && force.Contains("CreatureForceRules.Distance(pull, paidMass)")
            && force.Contains("Refund(pending.Player, pending.Cost)"),
            "Creature force actual payment, preview, mass verification and refund share the mass-scaled path");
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
