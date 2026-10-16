using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Core
{
    internal enum ConfigApplyTiming { Immediate, NextAction, Restart }

    internal static class ConfigReloadValidation
    {
        internal static ConfigApplyTiming Timing(ConfigDefinition definition)
        {
            if (definition.Section == "Progression" && definition.Key == "RuneHideCraftingStation"
                || definition.Section == "Dream System" && definition.Key == "DreamPotionRecipeEnabled") return ConfigApplyTiming.Restart;
            if (definition.Section == "Debug" && definition.Key == "AbilityCount"
                || definition.Section == "Dream System" && (definition.Key == "DreamInstanceCount"
                || definition.Key == "DreamRoomSize" || definition.Key == "DreamDungeonBaseHeight"
                || definition.Key == "DreamInstanceSpacing" || definition.Key == "DreamDungeonBaseX"
                || definition.Key == "DreamDungeonBaseZ")) return ConfigApplyTiming.Restart;
            if (definition.Section == "Blink" || definition.Section == "VFX" || definition.Section == "Audio"
                || definition.Section == "RunicBear" && definition.Key != "PassiveVFXEnabled"
                    && definition.Key != "StoneRingSlowEnabled" && definition.Key != "StoneRingSlowVFXEnabled"
                || definition.Section == "MarkAbilityReaction" && (definition.Key == "MarkInstantAbilityReactionDuration"
                || definition.Key == "MarkAbilityActiveColor")
                || definition.Section == "Dream System" && (definition.Key == "DreamPotionDuration"
                || definition.Key == "DreamTeleportTimeout")) return ConfigApplyTiming.NextAction;
            return ConfigApplyTiming.Immediate;
        }

        internal static bool Valid(ConfigEntryBase entry, object value)
        {
            if (value is float number && !Finite(number)) return false;
            if (value is Vector3 vector && (!Finite(vector.x) || !Finite(vector.y) || !Finite(vector.z))) return false;
            if (value is Color color && (!Finite(color.r) || !Finite(color.g) || !Finite(color.b) || !Finite(color.a))) return false;
            return entry.Description.AcceptableValues == null || entry.Description.AcceptableValues.IsValid(value);
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        // BepInEx silently retains malformed values and clamps ranges. Preflight the whole
        // known configuration so a bad save cannot partially change live/server balance.
        internal static Dictionary<ConfigDefinition, object> Parse(string text, ConfigFile file,
            Func<ConfigEntryBase, bool> include)
        {
            var result = new Dictionary<ConfigDefinition, object>();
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
                    if (separator < 0) throw new InvalidDataException("Malformed config line in [" + section + "].");
                    var definition = new ConfigDefinition(section, line.Substring(0, separator).Trim());
                    if (!file.ContainsKey(definition)) continue; // Retain compatibility with obsolete/unbound keys.
                    var entry = file[definition];
                    if (!include(entry)) continue; // Client disk values never replace server values, even for admins.
                    if (result.ContainsKey(definition)) throw new InvalidDataException("Duplicate setting: " + definition);
                    object value;
                    try { value = TomlTypeConverter.ConvertToValue(line.Substring(separator + 1).Trim(), entry.SettingType); }
                    catch (Exception error) { throw new InvalidDataException("Cannot read " + definition + ".", error); }
                    if (!Valid(entry, value)) throw new InvalidDataException("Invalid/out-of-range setting: " + definition);
                    result.Add(definition, value);
                }
            }
            var minKey = new ConfigDefinition("RunicBear", "StoneRingMinDistance");
            var maxKey = new ConfigDefinition("RunicBear", "StoneRingMaxDistance");
            if (file.ContainsKey(minKey) && file.ContainsKey(maxKey))
            {
                var min = (float)(result.TryGetValue(minKey, out var minValue) ? minValue : file[minKey].BoxedValue);
                var max = (float)(result.TryGetValue(maxKey, out var maxValue) ? maxValue : file[maxKey].BoxedValue);
                if (max <= min) throw new InvalidDataException("RunicBear StoneRingMaxDistance must exceed StoneRingMinDistance.");
            }
            return result;
        }
    }
}
