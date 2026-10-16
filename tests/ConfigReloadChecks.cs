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
            var balance = file.Bind("Blink", "BlinkBaseDistance", 10f,
                new ConfigDescription("", new AcceptableValueRange<float>(1, 100)));
            var enabled = file.Bind("Audio", "BlinkSoundEnabled", true);
            var count = file.Bind("Debug", "AbilityCount", 0,
                new ConfigDescription("", new AcceptableValueRange<int>(0, 2)));
            var parsed = ConfigReloadValidation.Parse("# comment\n[Blink]\nBlinkBaseDistance = 15.5\n[Audio]\nBlinkSoundEnabled = false", file, _ => true);
            check((float)parsed[balance.Definition] == 15.5f && !(bool)parsed[enabled.Definition], "reload preflight parses typed values without changing live config");
            check(balance.Value == 10f && enabled.Value, "preflight leaves real BepInEx values unchanged");
            check(File.ReadAllText(path) == "", "preflight never rewrites the cfg");
            var client = ConfigReloadValidation.Parse("[Blink]\nBlinkBaseDistance = NaN\n[Audio]\nBlinkSoundEnabled = false", file, entry => entry.Definition.Section == "Audio");
            check(client.Count == 1 && !client.ContainsKey(balance.Definition), "client ignores server disk balance including invalid values");
            foreach (var invalid in new[] { "NaN", "Infinity", "-Infinity", "101", "0", "broken" })
            {
                var failed = false;
                try { ConfigReloadValidation.Parse("[Audio]\nBlinkSoundEnabled = false\n[Blink]\nBlinkBaseDistance = " + invalid, file, _ => true); }
                catch (InvalidDataException) { failed = true; }
                check(failed && enabled.Value && balance.Value == 10f, "bad config rejected atomically: " + invalid);
            }
            foreach (var invalid in new[] { "[Blink", "[Blink]\nBlinkBaseDistance", "[Blink]\nBlinkBaseDistance = 12\nBlinkBaseDistance = 13" })
            {
                var failed = false;
                try { ConfigReloadValidation.Parse(invalid, file, _ => true); }
                catch (InvalidDataException) { failed = true; }
                check(failed, "reject malformed section/line/duplicate key");
            }
            var obsolete = ConfigReloadValidation.Parse("[Old]\nRemovedKey = anything=else", file, _ => true);
            check(obsolete.Count == 0, "obsolete config entries retain compatibility");
            check(ConfigReloadValidation.Timing(balance.Definition) == ConfigApplyTiming.NextAction, "Blink balance applies on next cast");
            check(ConfigReloadValidation.Timing(count.Definition) == ConfigApplyTiming.Restart, "debug ability registration requires restart");
            check(ConfigReloadValidation.Timing(new ConfigDefinition("Progression", "RuneHideCraftingStation")) == ConfigApplyTiming.Restart, "rune hide station registration requires restart");
            check(ConfigReloadValidation.Timing(new ConfigDefinition("Dream System", "DreamPotionRecipeEnabled")) == ConfigApplyTiming.Restart, "Dream Potion recipe registration requires restart");
            check(ConfigReloadValidation.Timing(new ConfigDefinition("Runic Deer", "RunicDeerSpawnChance")) == ConfigApplyTiming.Immediate, "Runic Deer spawn settings refresh without a second watcher");
            check(ConfigReloadValidation.Timing(new ConfigDefinition("RunicBear", "StoneRingDamage")) == ConfigApplyTiming.NextAction, "bear balance is snapshotted per cast through the existing reload service");
            check(ConfigReloadValidation.Timing(new ConfigDefinition("RunicBear", "StoneRingSlowEnabled")) == ConfigApplyTiming.Immediate, "bindings can be disabled during an active volley");
            check(ConfigReloadValidation.Timing(new ConfigDefinition("RunicBear", "StoneRingSlowPercent")) == ConfigApplyTiming.NextAction, "binding percentage is snapshotted for the next cast");
            file.Bind("RunicBear", "StoneRingSlowPercent", 90f, new ConfigDescription("", new AcceptableValueRange<float>(0, 99)));
            foreach (var invalid in new[] { "-1", "100", "NaN", "Infinity" })
            {
                var failed = false;
                try { ConfigReloadValidation.Parse("[RunicBear]\nStoneRingSlowPercent = " + invalid, file, _ => true); }
                catch (InvalidDataException) { failed = true; }
                check(failed, "invalid binding percentage is rejected before reload: " + invalid);
            }
            file.Bind("RunicBear", "StoneRingMinDistance", 5f);
            file.Bind("RunicBear", "StoneRingMaxDistance", 20f);
            foreach (var invalid in new[] { "[RunicBear]\nStoneRingMaxDistance = 5", "[RunicBear]\nStoneRingMinDistance = 25" })
            {
                var failed = false;
                try { ConfigReloadValidation.Parse(invalid, file, _ => true); }
                catch (InvalidDataException) { failed = true; }
                check(failed, "bear minimum and maximum distances are validated together before live reload");
            }
            check(ConfigReloadValidation.Timing(new ConfigDefinition("Debug", "EnableCommands")) == ConfigApplyTiming.Immediate, "debug command gate changes live");
            check(ConfigReloadValidation.Timing(new ConfigDefinition("Dream System", "DreamRoomSize")) == ConfigApplyTiming.Restart, "dream layout stays fixed until restart");
            check(ConfigReloadValidation.Timing(new ConfigDefinition("Dream System", "DreamPotionDuration")) == ConfigApplyTiming.NextAction, "new dream potion duration applies on next consumption");
            File.WriteAllText(path, "[Blink]\nBlinkBaseDistance = 16\n");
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
