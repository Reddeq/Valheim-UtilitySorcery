using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace ReddeqsUtilitySorcery.Core
{
    internal static class CompactConfigMigration
    {
        private static ConfigDefinition Key(string section, string name) => new ConfigDefinition(section, name);
        private static readonly ConfigDefinition[] PublicKeys =
        {
            Key("Input", "UseAbility"), Key("Input", "SwitchAbility"), Key("Input", "EnableGamepadGestures"),
            Key("Gameplay", "AwakeningDelaySeconds"), Key("Gameplay", "SkillGainMultiplier"), Key("Gameplay", "AnomalyFrequencyMultiplier"),
            Key("Accessibility", "EffectsVolume"), Key("Accessibility", "ReduceScreenEffects"),
            Key("Compatibility", "ExperimentalLivingRagdoll"),
            Key("Debug", "DebugMode"), Key("Debug", "EnableLogging"), Key("Debug", "NetworkLogging"), Key("Debug", "ClairvoyanceDepthShowClassification")
        };
        private static readonly HashSet<ConfigDefinition> PublicKeySet = new HashSet<ConfigDefinition>(PublicKeys);

        // Run before the first Bind: BepInEx has already read old unbound entries.
        // Reload after an atomic replacement clears its orphaned-entry dictionary.
        internal static void Apply(ConfigFile config, ManualLogSource log)
        {
            var path = config.ConfigFilePath;
            if (!File.Exists(path) || config.Count != 0) return;
            string temp = null;
            var save = config.SaveOnConfigSet;
            try
            {
                var old = File.ReadAllText(path);
                if (!TryRewrite(old, out var compact)) return;
                var suffix = Guid.NewGuid().ToString("N");
                temp = path + ".compact-" + suffix + ".tmp";
                var backup = path + ".pre-compact-" + suffix + ".bak";
                File.WriteAllText(temp, compact, new UTF8Encoding(false));
                // Atomic replacement on the same filesystem preserves the complete
                // original, including any removed custom tuning and comments.
                File.Replace(temp, path, backup);
                config.SaveOnConfigSet = false;
                config.Reload();
                log.LogInfo("Migrated compact Utility Sorcery configuration. Original: " + backup);
            }
            catch (Exception error)
            {
                // Never delete the only copy of a configuration on a migration error.
                log.LogWarning("Compact config migration failed; old settings are ignored unless still bound: " + error);
            }
            finally
            {
                config.SaveOnConfigSet = save;
                try { if (temp != null && File.Exists(temp)) File.Delete(temp); }
                catch (Exception error) { log.LogWarning("Cannot remove migration temporary file: " + error.Message); }
            }
        }

        internal static bool TryRewrite(string text, out string compact)
        {
            compact = text;
            var values = new Dictionary<ConfigDefinition, string>();
            var section = "";
            using (var reader = new StringReader(text))
            {
                string raw;
                while ((raw = reader.ReadLine()) != null)
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    if (line.StartsWith("[", StringComparison.Ordinal))
                    {
                        if (!line.EndsWith("]", StringComparison.Ordinal)) throw new InvalidDataException("Malformed config section.");
                        section = line.Substring(1, line.Length - 2);
                        continue;
                    }
                    var separator = line.IndexOf('=');
                    if (separator <= 0 || section.Length == 0) throw new InvalidDataException("Malformed config entry.");
                    var key = Key(section, line.Substring(0, separator).Trim());
                    if (values.ContainsKey(key)) throw new InvalidDataException("Duplicate config entry: " + key);
                    values.Add(key, line.Substring(separator + 1).Trim());
                }
            }
            if (values.Keys.All(PublicKeySet.Contains)) return false;

            void Move(string oldSection, string oldName, string newSection, string newName)
            {
                var target = Key(newSection, newName);
                if (!values.ContainsKey(target) && values.TryGetValue(Key(oldSection, oldName), out var oldValue))
                    values[target] = oldValue;
            }
            Move("Progression", "AwakeningDelaySeconds", "Gameplay", "AwakeningDelaySeconds");
            Move("Telekinesis", "ExperimentalLivingRagdoll", "Compatibility", "ExperimentalLivingRagdoll");
            Move("Telekinesis", "NetworkDebugLogging", "Debug", "NetworkLogging");

            // Merging two independent old switches must never silently broaden
            // privileges. Only retain an enabled mode if BOTH were enabled.
            var debug = Key("Debug", "DebugMode");
            bool WasEnabled(string s, string k) => values.TryGetValue(Key(s, k), out var v)
                && bool.TryParse(v, out var enabled) && enabled;
            if (!values.ContainsKey(debug) && (values.ContainsKey(Key("Progression", "DebugMode"))
                || values.ContainsKey(Key("Debug", "EnableCommands"))))
                values[debug] = WasEnabled("Progression", "DebugMode") && WasEnabled("Debug", "EnableCommands") ? "true" : "false";

            var output = new StringBuilder("# Migrated Utility Sorcery configuration. Removed tuning is retained in the backup.\n");
            foreach (var group in PublicKeys.Where(values.ContainsKey).GroupBy(k => k.Section))
            {
                output.AppendLine().Append('[').Append(group.Key).AppendLine("]");
                foreach (var key in group) output.Append(key.Key).Append(" = ").AppendLine(values[key]);
            }
            compact = output.ToString();
            return true;
        }
    }
}
