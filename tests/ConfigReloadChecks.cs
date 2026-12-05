using System;
using System.IO;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

internal static class ConfigReloadChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var directory = Path.Combine(Path.GetTempPath(), "UtilitySorceryConfigChecks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "test.cfg");
        try
        {
            File.WriteAllText(path, "");
            var file = new ConfigFile(path, false) { SaveOnConfigSet = false };
            var balance = file.Bind("Shift", "ProbeDepth", 10f,
                new ConfigDescription("", new AcceptableValueRange<float>(1, 100)));
            var enabled = file.Bind("Audio", "ShiftSoundEnabled", true);
            var count = file.Bind("Debug", "AbilityCount", 0,
                new ConfigDescription("", new AcceptableValueRange<int>(0, 2)));
            var parsed = ConfigReloadValidation.Parse("# comment\n[Shift]\nProbeDepth = 15.5\n[Audio]\nShiftSoundEnabled = false", file, _ => true);
            check((float)parsed[balance.Definition] == 15.5f && !(bool)parsed[enabled.Definition], "reload preflight parses typed values without changing live config");
            check(balance.Value == 10f && enabled.Value, "preflight leaves real BepInEx values unchanged");
            check(File.ReadAllText(path) == "", "preflight never rewrites the cfg");
            var client = ConfigReloadValidation.Parse("[Shift]\nProbeDepth = NaN\n[Audio]\nShiftSoundEnabled = false", file, entry => entry.Definition.Section == "Audio");
            check(client.Count == 1 && !client.ContainsKey(balance.Definition), "client ignores server disk balance including invalid values");
            foreach (var invalid in new[] { "NaN", "Infinity", "-Infinity", "101", "0", "broken" })
            {
                var failed = false;
                try { ConfigReloadValidation.Parse("[Audio]\nShiftSoundEnabled = false\n[Shift]\nProbeDepth = " + invalid, file, _ => true); }
                catch (InvalidDataException) { failed = true; }
                check(failed && enabled.Value && balance.Value == 10f, "bad config rejected atomically: " + invalid);
            }
            foreach (var invalid in new[] { "[Shift", "[Shift]\nProbeDepth", "[Shift]\nProbeDepth = 12\nProbeDepth = 13" })
            {
                var failed = false;
                try { ConfigReloadValidation.Parse(invalid, file, _ => true); }
                catch (InvalidDataException) { failed = true; }
                check(failed, "reject malformed section/line/duplicate key");
            }
            var obsolete = ConfigReloadValidation.Parse("[Old]\nRemovedKey = anything=else", file, _ => true);
            check(obsolete.Count == 0, "obsolete config entries retain compatibility");
            check(ConfigReloadValidation.Timing(balance.Definition) == ConfigApplyTiming.NextAction, "Shift balance applies on next cast");
            check(ConfigReloadValidation.Timing(count.Definition) == ConfigApplyTiming.Restart, "debug ability registration requires restart");
            var oldCreatures = ConfigReloadValidation.Parse("[RunicBear]\nStoneRingDamage = 999\n[RunicDeer]\nSpawnChance = 100", file, _ => true);
            check(oldCreatures.Count == 0, "obsolete runic creature settings are ignored");
            check(ConfigReloadValidation.Timing(new ConfigDefinition("Debug", "DebugMode")) == ConfigApplyTiming.Immediate, "debug command gate changes live");
            var compact = new ModConfig(file);
            foreach (var setting in new[] { compact.SkillGainMultiplier, compact.AnomalyFrequencyMultiplier, compact.EffectsVolume })
                check(!ConfigReloadValidation.Valid(setting, float.NaN) && !ConfigReloadValidation.Valid(setting, float.PositiveInfinity),
                    "new multiplier rejects nonfinite values: " + setting.Definition);
            File.WriteAllText(path, "[Shift]\nProbeDepth = 16\n");
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                file.Reload();
                check(balance.Value == 16, "real BepInEx Reload works while validated file is held read-only");
                var blocked = false;
                try { using (var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { } }
                catch (IOException) { blocked = true; }
                check(blocked, "writer cannot race validation and live Reload");
            }
        }
        finally
        {
            File.Delete(path);
            Directory.Delete(directory);
        }
    }
}
