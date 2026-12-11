using System;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;

internal static class ConfigReloadChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var directory = Path.Combine(Path.GetTempPath(), "UtilitySorceryConfigChecks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "test.cfg");
        try
        {
            Migration(check, directory);
            File.WriteAllText(path, "");
            var file = new ConfigFile(path, false) { SaveOnConfigSet = false };
            var config = new ModConfig(file);
            var physics = new TelekinesisConfig(file);
            var balance = config.SkillGainMultiplier;
            var enabled = config.ReduceScreenEffects;
            var parsed = ConfigReloadValidation.Parse("# comment\n[Gameplay]\nSkillGainMultiplier = 2.5\n[Accessibility]\nReduceScreenEffects = true", file, _ => true);
            check((float)parsed[balance.Definition] == 2.5f && (bool)parsed[enabled.Definition],
                "reload preflight parses typed values without changing live config");
            check(balance.Value == 1f && !enabled.Value, "preflight leaves real BepInEx values unchanged");
            check(File.ReadAllText(path) == "", "preflight never rewrites the cfg");
            var client = ConfigReloadValidation.Parse("[Gameplay]\nSkillGainMultiplier = NaN\n[Accessibility]\nReduceScreenEffects = true", file,
                entry => entry.Definition.Section == "Accessibility");
            check(client.Count == 1 && !client.ContainsKey(balance.Definition), "client ignores server disk balance including invalid values");
            foreach (var invalid in new[] { "NaN", "Infinity", "-Infinity", "11", "0", "broken" })
            {
                var failed = false;
                try { ConfigReloadValidation.Parse("[Accessibility]\nReduceScreenEffects = true\n[Gameplay]\nSkillGainMultiplier = " + invalid, file, _ => true); }
                catch (InvalidDataException) { failed = true; }
                check(failed && !enabled.Value && balance.Value == 1f, "bad config rejected atomically: " + invalid);
            }
            foreach (var invalid in new[] { "[Gameplay", "[Gameplay]\nSkillGainMultiplier", "[Gameplay]\nSkillGainMultiplier = 2\nSkillGainMultiplier = 3" })
            {
                var failed = false;
                try { ConfigReloadValidation.Parse(invalid, file, _ => true); }
                catch (InvalidDataException) { failed = true; }
                check(failed, "reject malformed section/line/duplicate key");
            }
            var obsolete = ConfigReloadValidation.Parse("[Old]\nRemovedKey = anything=else\n[RunicBear]\nStoneRingDamage = 999\n[RunicDeer]\nSpawnChance = 100", file, _ => true);
            check(obsolete.Count == 0, "obsolete config entries are ignored");
            check(ConfigReloadValidation.Timing(config.AnomalyFrequencyMultiplier.Definition) == ConfigApplyTiming.NextAction,
                "anomaly frequency applies to the next exploration cycle");
            check(ConfigReloadValidation.Timing(config.EnableGamepadGestures.Definition) == ConfigApplyTiming.Restart,
                "gamepad gestures require restart");
            check(ConfigReloadValidation.Timing(config.DebugMode.Definition) == ConfigApplyTiming.Immediate
                && ConfigReloadValidation.Timing(physics.ExperimentalLivingRagdoll.Definition) == ConfigApplyTiming.Immediate,
                "debug and compatibility gates apply live");
            foreach (var setting in new[] { config.SkillGainMultiplier, config.AnomalyFrequencyMultiplier, config.EffectsVolume })
                check(!ConfigReloadValidation.Valid(setting, float.NaN) && !ConfigReloadValidation.Valid(setting, float.PositiveInfinity),
                    "new multiplier rejects nonfinite values: " + setting.Definition);
            File.WriteAllText(path, "[Gameplay]\nSkillGainMultiplier = 2\n");
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                file.Reload();
                check(balance.Value == 2f, "real BepInEx Reload works while validated file is held read-only");
                var blocked = false;
                try { using (var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { } }
                catch (IOException) { blocked = true; }
                check(blocked, "writer cannot race validation and live Reload");
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void Migration(Action<bool, string> check, string directory)
    {
        const string old = "# old preferences\n[Input]\nUseAbility = J\nSwitchAbility = K\nEnableGamepadGestures = false\n"
            + "[Progression]\nDebugMode = true\nAwakeningDelaySeconds = 600\n[Debug]\nEnableCommands = false\nEnableLogging = true\n"
            + "[Telekinesis]\nExperimentalLivingRagdoll = false\nNetworkDebugLogging = true\nBaseThrowPower = 99\n[RunicBear]\nSpawnChance = 1\n";
        check(CompactConfigMigration.TryRewrite(old, out var compact)
            && !compact.Contains("BaseThrowPower") && !compact.Contains("RunicBear") && !compact.Contains("EnableCommands")
            && compact.Contains("DebugMode = false"), "migration removes old tuning without broadening debug privileges");
        check(!CompactConfigMigration.TryRewrite(compact, out var unchanged) && unchanged == compact, "migration is idempotent");
        const string stage1 = "[Debug]\nClairvoyanceDepthDiagnostic = true\nClairvoyanceDepthShowClassification = false\n";
        check(CompactConfigMigration.TryRewrite(stage1, out var stage2)
            && !stage2.Contains("ClairvoyanceDepthDiagnostic =")
            && stage2.Contains("ClairvoyanceDepthShowClassification = false"),
            "stage one diagnostic toggle retires while new classification preference survives migration");
        check(CompactConfigMigration.TryRewrite(old.Replace("EnableCommands = false", "EnableCommands = true"), out var both)
            && both.Contains("DebugMode = true"), "migration retains explicitly enabled debug tools and commands");
        check(CompactConfigMigration.TryRewrite(old + "\n[Gameplay]\nAwakeningDelaySeconds = 900\n", out var newer)
            && newer.Contains("AwakeningDelaySeconds = 900") && !newer.Contains("AwakeningDelaySeconds = 600"), "new explicit key takes priority");

        var path = Path.Combine(directory, "migration.cfg");
        File.WriteAllText(path, old);
        var file = new ConfigFile(path, false);
        CompactConfigMigration.Apply(file, Logger.CreateLogSource("CompactConfigChecks"));
        file.SaveOnConfigSet = false;
        var config = new ModConfig(file);
        var physics = new TelekinesisConfig(file);
        file.Save();
        var backups = Directory.GetFiles(directory, "migration.cfg.pre-compact-*.bak");
        check(backups.Length == 1 && File.ReadAllText(backups[0]) == old, "migration preserves exact original backup");
        check(config.UseAbility.Value.MainKey == UnityEngine.KeyCode.J && config.SwitchAbility.Value.MainKey == UnityEngine.KeyCode.K
            && !config.EnableGamepadGestures.Value && config.AwakeningDelaySeconds.Value == 600f && !config.DebugMode.Value
            && config.EnableDebugLogging.Value && !physics.ExperimentalLivingRagdoll.Value && physics.NetworkDebugLogging.Value,
            "migration keeps shortcuts and compatible preferences");
        var saved = File.ReadAllText(path);
        check(file.Count == 12 && !saved.Contains("BaseThrowPower") && !saved.Contains("EnableCommands") && !saved.Contains("[RunicBear]"),
            "BepInEx save after migration cannot resurrect orphaned tuning");
    }
}
