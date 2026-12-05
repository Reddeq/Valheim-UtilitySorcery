using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

internal static class InternalIdentifierChecks
{
    private static IEnumerable<string> Constants(Type type) => type.GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue());
    private static string[] GroupedConstants(Type type) => type.GetNestedTypes(BindingFlags.Public).SelectMany(Constants).ToArray();
    private static void Convention(Action<bool, string> check, IEnumerable<string> values, string pattern, string category)
    {
        var ids = values.ToArray();
        var invalid = ids.Where(id => !Regex.IsMatch(id, pattern)).ToArray();
        check(invalid.Length == 0, category + " follow their naming convention"
            + (invalid.Length == 0 ? "" : ": " + string.Join(", ", invalid)));
        check(ids.Distinct(StringComparer.Ordinal).Count() == ids.Length, category + " are unique");
        check(ids.Select(id => id.GetStableHashCode()).Distinct().Count() == ids.Length, category + " have distinct real Valheim stable hashes");
    }
    internal static void Run(Action<bool, string> check)
    {
        Convention(check, Constants(typeof(AbilityIds)), "^[a-z][a-z0-9]*(?:_[a-z0-9]+)*$", "ability IDs");
        Convention(check, Constants(typeof(ModifierIds)), "^[a-z][A-Za-z0-9]*$", "modifier IDs");
        Convention(check, GroupedConstants(typeof(SorceryRpcIds)), @"^reddeq\.utilitysorcery\.rpc\.[a-z_]+\.[a-z_]+\.v[1-9][0-9]*$", "RPC IDs");
        Convention(check, GroupedConstants(typeof(SorceryZdoKeys)), @"^reddeq\.utilitysorcery\.zdo\.[a-z_]+\.[a-z_]+(?:\.v1)?$", "ZDO keys");
        Convention(check, Constants(typeof(SorcerySaveKeys)), @"^reddeq\.utilitysorcery\.save\.[a-z_]+$", "player save keys");
        Convention(check, Constants(typeof(SorceryAudioIds)), "^[a-z][a-z0-9]*(?:_[a-z0-9]+)*$", "audio registry IDs");
        Convention(check, Constants(typeof(SorceryConfigSections)), "^[A-Z][A-Za-z0-9]*$", "config sections");
        check(AbilityIds.Telekinesis == "telekinesis" && ModifierIds.AirShift == "airShift", "gameplay IDs use the approved exact case");
        Convention(check, Constants(typeof(SkillIds)), @"^reddeq\.utilitysorcery\.skill\.[a-z_]+$", "ability skill IDs");

        var data = new PlayerSorceryData { version = 3 };
        SorceryProgression.FirstAwakening(data);
        SorceryProgression.Learn(data, AbilityIds.Shift);
        SorceryProgression.Learn(data, AbilityIds.Telekinesis);
        SorceryProgression.Learn(data, AbilityIds.Clairvoyance);
        foreach (var modifier in Constants(typeof(ModifierIds)))
        {
            var owner = modifier == ModifierIds.Afterimage ? AbilityIds.Clairvoyance : modifier == ModifierIds.Impulse || modifier == ModifierIds.Recall||modifier==ModifierIds.QuickThrow||modifier==ModifierIds.Suspension || modifier == ModifierIds.Push || modifier == ModifierIds.Pull ? AbilityIds.Telekinesis : AbilityIds.Shift;
            check(SorceryProgression.LearnModifier(data, owner, modifier), "learn distinct ability modifier: " + modifier);
            check(!SorceryProgression.LearnModifier(data, owner, modifier), "duplicate modifier cannot create a second ownership record: " + modifier);
            SorceryProgression.SetParameter(data, owner, modifier, true);
        }
        SorceryProgression.Assign(data, 1, AbilityIds.Telekinesis);
        var json = SorceryDataCodec.Serialize(data);
        var restored = SorceryDataCodec.Deserialize(json, out var repaired);
        check(!repaired && restored.version == 3 && SorceryProgression.Selected(restored) == AbilityIds.Telekinesis,
            "current progression roundtrip retains canonical selected Telekinesis without repair");
        check(restored.learnedAbilities.Count == 3 && SorceryProgression.FindAbility(restored, "Telekinesis") == null,
            "roundtrip does not introduce a second differently cased Telekinesis");
        foreach (var modifier in Constants(typeof(ModifierIds)))
        {
            var owner = modifier == ModifierIds.Afterimage ? AbilityIds.Clairvoyance : modifier == ModifierIds.Impulse || modifier == ModifierIds.Recall||modifier==ModifierIds.QuickThrow||modifier==ModifierIds.Suspension || modifier == ModifierIds.Push || modifier == ModifierIds.Pull ? AbilityIds.Telekinesis : AbilityIds.Shift;
            check(SorceryProgression.ModifierLearned(restored, owner, modifier)
                && SorceryProgression.Parameter(restored, owner, modifier), "canonical modifier ownership and enabled state survive serialization: " + modifier);
        }
        SorceryProgression.SetParameter(restored, AbilityIds.Shift, ModifierIds.AirShift, false);
        check(!SorceryProgression.Parameter(SorceryDataCodec.Copy(restored), AbilityIds.Shift, ModifierIds.AirShift),
            "airShift OFF persists independently of its modifier ID");
        check(!json.Contains("allowAirShift", StringComparison.Ordinal) && json.Contains("\"airShift\"", StringComparison.Ordinal),
            "new progression serializes canonical modifier IDs only");
        var booleanData = new PlayerSorceryData { version = 1 };
        booleanData.abilities.shift.airShiftEnabled = true;
        check(SorceryDataCodec.Copy(booleanData).abilities.shift.airShiftEnabled, "Air Shift boolean field has a separate serializable name");

        var assembly = typeof(ModConstants).Assembly;
        // Shift's constructor binds native Player teleport fields, so only its source metadata is audited below.
        // Telekinesis metadata can be constructed without a Unity scene.
        var telekinesis = (IUtilityAbility)Activator.CreateInstance(assembly.GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.TelekinesisAbility", true),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { null }, null);
        var registry = new AbilityRegistry(_ => { });
        registry.Register(telekinesis);
        check(registry.OrderedIds.SequenceEqual(new[] { AbilityIds.Telekinesis })
            && registry.TryGet(AbilityIds.Telekinesis, out _) && !registry.TryGet("Telekinesis", out _), "real ability registry has one Telekinesis and deterministic canonical cycling");

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
        if (root == null) throw new InvalidOperationException("Repository root not found for identifier audit.");
        var shiftSource = File.ReadAllText(Path.Combine(root.FullName, "src", "Abilities", "Shift", "ShiftAbility.cs"));
        check(Regex.Matches(shiftSource, @"new AbilityParameterDefinition\(ModifierIds\.(\w+)").Select(m => m.Groups[1].Value)
            .SequenceEqual(new[] { "AirShift", "ActiveDefensiveShift", "PassiveDefensiveShift", "OffensiveShift" }),
            "actual Shift source registers exactly the four canonical modifier constants");
        var sources = Directory.GetFiles(Path.Combine(root.FullName, "src"), "*.cs", SearchOption.AllDirectories);
        var registrations = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in sources)
        {
            var source = File.ReadAllText(file);
            check(!Regex.IsMatch(source, "\"(?:US_[A-Za-z0-9_]*|RUS_[A-Za-z0-9_]*|rus_dream_[a-z_]+|allowAirShift|telekinezis_loop)\"|\"(?:us\\.runic_|reddeq\\.us\\.|reddeq\\.utility_sorcery)"),
                "no obsolete active internal IDs: " + Path.GetRelativePath(root.FullName, file));
            if (Regex.IsMatch(source, "\"reddeq\\.utilitysorcery\\.(?:rpc|zdo|save)\\."))
                check(Path.GetFileName(file) is "SorceryRpcIds.cs" or "SorceryZdoKeys.cs", "protocol/storage literals have a single catalog: " + Path.GetFileName(file));
            foreach (Match match in Regex.Matches(source, @"\bRegister(?:<[^>]+>)?\(\s*(SorceryRpcIds\.\w+\.\w+)\s*,"))
                registrations[match.Groups[1].Value] = registrations.GetValueOrDefault(match.Groups[1].Value) + 1;
        }
        var allSource = string.Join("\n", sources.Select(File.ReadAllText));
        check(Regex.Matches(allSource, @"SkillManager\.Instance\.AddSkill\(").Count == 1, "exactly one native custom skill registration site");
        check(Regex.Matches(allSource, @"new ShiftAbility\(").Count == 1 && Regex.Matches(allSource, @"new TelekinesisAbility\(").Count == 1,
            "one registration construction site per production ability");
        foreach (var group in typeof(SorceryRpcIds).GetNestedTypes())
            foreach (var field in group.GetFields())
                check(registrations.GetValueOrDefault("SorceryRpcIds." + group.Name + "." + field.Name) == 1,
                    "one handler registration site for " + group.Name + "." + field.Name);

        foreach (var resource in Constants(typeof(SorceryAssets.Audio)).Concat(Constants(typeof(SorceryAssets.Textures))))
        {
            // This recording was already optional and absent in the repository before renaming.
            if (resource == SorceryAssets.Audio.RunicDeerShift || resource == SorceryAssets.Audio.RunicBearAmbient) continue;
            // Legacy names remain stable for compatibility, but the new SFX pack
            // deliberately excludes their old recordings (audited by AudioChecks).
            if (resource == SorceryAssets.Audio.TelekinesisGrab || resource == SorceryAssets.Audio.TelekinesisThrow) continue;
            using var stream = assembly.GetManifestResourceStream(resource);
            check(stream != null && stream.Length > 0, "renamed runtime resource resolves in the compiled DLL: " + resource);
        }
        foreach (var modifier in Constants(typeof(ModifierIds)))
        {
            var name = SorceryAssets.ModifierTextureFile(modifier);
            var owner = modifier == ModifierIds.Afterimage ? AbilityIds.Clairvoyance : modifier == ModifierIds.Impulse || modifier == ModifierIds.Recall||modifier==ModifierIds.QuickThrow||modifier==ModifierIds.Suspension || modifier == ModifierIds.Push || modifier == ModifierIds.Pull ? AbilityIds.Telekinesis : AbilityIds.Shift;
            check(Regex.IsMatch(name, "^[a-z0-9]+(?:_[a-z0-9]+)*\\.png$") && File.Exists(Path.Combine(root.FullName, "assets", "ui", "trance", "modifiers", owner, name)),
                "modifier ID resolves to its snake_case asset: " + modifier);
            using var stream = assembly.GetManifestResourceStream("ReddeqsUtilitySorcery.Trance.modifiers." + owner + "." + name);
            check(stream != null, "modifier asset is actually embedded: " + modifier);
        }
        foreach (var file in Directory.GetFiles(Path.Combine(root.FullName, "assets"), "*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f) is ".png" or ".wav"))
            check(Regex.IsMatch(Path.GetFileName(file), "^[a-z0-9]+(?:_[a-z0-9]+)*\\.(?:png|wav)$"), "asset filename convention: " + Path.GetFileName(file));
        ConfigDefinitions(check, assembly, root.FullName);
    }

    private static void ConfigDefinitions(Action<bool, string> check, Assembly assembly, string root)
    {
        var path = Path.Combine(root, ".tools", "identifier-config-check-" + Guid.NewGuid().ToString("N") + ".cfg");
        var config = new ConfigFile(path, false) { SaveOnConfigSet = false };
        foreach (var name in new[] { "Core.ModConfig", "Progression.EarlyProgressionConfig",
            "Equipment.SorcerersMarkVisualConfig", "Equipment.MarkAbilityReactionConfig", "Equipment.PassiveIndicatorConfig",
            "Abilities.Shift.DefensiveShiftConfig", "Abilities.Shift.OffensiveShiftConfig", "Abilities.Telekinesis.TelekinesisConfig", "Abilities.Telekinesis.ImpulseConfig", "Abilities.Telekinesis.QuickThrowConfig", "Abilities.Telekinesis.RecallConfig", "Abilities.Telekinesis.SuspensionConfig", "Effects.SorceryEffectConfig" })
            Activator.CreateInstance(assembly.GetType("ReddeqsUtilitySorcery." + name, true), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new object[] { config }, null);
        foreach (var pair in config)
        {
            check(Regex.IsMatch(pair.Key.Section, "^[A-Z][A-Za-z0-9]*$") && Regex.IsMatch(pair.Key.Key, "^[A-Z][A-Za-z0-9]*$"),
                "actual bound config definition follows PascalCase: " + pair.Key);
            check(ConfigReloadValidation.Valid(pair.Value, pair.Value.DefaultValue), "real config default lies in its unchanged acceptable range: " + pair.Key);
        }
        check(!config.Keys.Any(key => key.Section == SorceryConfigSections.RunicDeer || key.Section == SorceryConfigSections.RunicDeerVisual
            || key.Section == SorceryConfigSections.RunicBear || key.Section == SorceryConfigSections.RunicBearVisual),
            "runic creature settings are no longer public config definitions");
        check(new ModConfig(config).ShiftCooldown.Value == 0f, "actual Shift cooldown default is preserved");
        bool AdminOnly(ConfigEntryBase entry) => entry.Description.Tags.Any(tag => tag != null
            && (tag.GetType().GetField("IsAdminOnly")?.GetValue(tag) ?? tag.GetType().GetProperty("IsAdminOnly")?.GetValue(tag)) is true);
        check(AdminOnly(config[new ConfigDefinition(SorceryConfigSections.Compatibility, "ExperimentalLivingRagdoll")]), "ragdoll compatibility retains its admin-only synchronization tags");
        check(AdminOnly(config[new ConfigDefinition(SorceryConfigSections.Debug, "DebugMode")])
            && !config.ContainsKey(new ConfigDefinition(SorceryConfigSections.Debug, "EnableCommands")),
            "debug commands share the synchronized admin-only DebugMode setting");
        check(!config.Keys.Any(key => key.Section == SorceryConfigSections.SorcerersMarkVisual
            || key.Section == SorceryConfigSections.MarkAbilityReaction || key.Section == SorceryConfigSections.PassiveIndicators
            || key.Section == SorceryConfigSections.SorceryEffects), "detailed visual settings are not public");
        check(new[] {"AwakeningDelaySeconds", "SkillGainMultiplier", "AnomalyFrequencyMultiplier"}
            .All(key => AdminOnly(config[new ConfigDefinition(SorceryConfigSections.Gameplay, key)])),
            "global gameplay settings retain server synchronization tags");
        check(!AdminOnly(config[new ConfigDefinition(SorceryConfigSections.Accessibility, "EffectsVolume")])
            && !AdminOnly(config[new ConfigDefinition(SorceryConfigSections.Accessibility, "ReduceScreenEffects")])
            && !AdminOnly(config[new ConfigDefinition(SorceryConfigSections.Debug, "NetworkLogging")]),
            "accessibility and diagnostic logging are local");
        check(!AdminOnly(config[new ConfigDefinition(SorceryConfigSections.Input, "EnableGamepadGestures")])
            && ConfigReloadValidation.Timing(new ConfigDefinition(SorceryConfigSections.Input, "EnableGamepadGestures")) == ConfigApplyTiming.Restart,
            "gamepad gestures remain a local restart-required setting");
        check(!config.Keys.Any(key => new[] { "DreamSystem", "ProgressionTestEconomy", "QuickThrow", "Recall", "Impulse", "Suspension" }.Contains(key.Section)),
            "removed ability and progression settings are never registered");
        var expected = new[] {
            "Input.UseAbility", "Input.SwitchAbility", "Input.EnableGamepadGestures",
            "Gameplay.AwakeningDelaySeconds", "Gameplay.SkillGainMultiplier", "Gameplay.AnomalyFrequencyMultiplier",
            "Accessibility.EffectsVolume", "Accessibility.ReduceScreenEffects", "Compatibility.ExperimentalLivingRagdoll",
            "Debug.DebugMode", "Debug.EnableLogging", "Debug.NetworkLogging" };
        check(config.Count == 12 && config.Keys.Select(k => k.Section + "." + k.Key).OrderBy(k => k)
            .SequenceEqual(expected.OrderBy(k => k)), "public config contract is exactly twelve entries");
        var exampleText = File.ReadAllText(Path.Combine(root, "docs", "config_example.cfg"));
        var example = ConfigReloadValidation.Parse(exampleText, config, _ => true);
        var section = "";
        var missing = new List<string>();
        foreach (var raw in File.ReadLines(Path.Combine(root, "docs", "config_example.cfg")))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
            if (line.StartsWith("[", StringComparison.Ordinal))
            {
                section = line.Substring(1, line.Length - 2);
                continue;
            }
            var key = new ConfigDefinition(section, line.Substring(0, line.IndexOf('=')).Trim());
            if (!example.ContainsKey(key)) missing.Add(key.ToString());
        }
        check(missing.Count == 0 && example.Count == Regex.Matches(exampleText, @"(?m)^\w+\s*=").Count,
            "portable cfg example parses through the real preflight: " + string.Join(", ", missing));
        var mismatched = example.Where(pair => !pair.Value.Equals(config[pair.Key].DefaultValue))
            .Select(pair => pair.Key + ": example=" + pair.Value + ", default=" + config[pair.Key].DefaultValue).ToArray();
        check(mismatched.Length == 0, "portable cfg example contains only current defaults: " + string.Join("; ", mismatched));
    }
}
