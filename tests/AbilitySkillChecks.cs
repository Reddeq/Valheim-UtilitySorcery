using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Jotunn.Configs;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Skills;

internal static class AbilitySkillChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var assembly = typeof(SkillService).Assembly;
        var registration = assembly.GetType("ReddeqsUtilitySorcery.Skills.AbilitySkills", true);
        var definitions = (IReadOnlyDictionary<string, SkillConfig>)registration.GetMethod("CreateConfigs",
            BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        check(definitions.Count == 4 && definitions.Keys.OrderBy(x => x).SequenceEqual(new[] { "clairvoyance", "entanglement", "shift", "telekinesis" }),
            "registration catalog contains exactly the four production ability skills");
        check(definitions[AbilityIds.Shift].Identifier == SkillIds.Shift
            && definitions[AbilityIds.Telekinesis].Identifier == SkillIds.Telekinesis
            && definitions[AbilityIds.Clairvoyance].Identifier == SkillIds.Clairvoyance
            && definitions[AbilityIds.Entanglement].Identifier == SkillIds.Entanglement,
            "each ability maps to its permanent skill identifier");
        check(definitions.Values.Select(x => x.Identifier).Distinct().Count() == 4
            && definitions.Values.Select(x => x.UID).Distinct().Count() == 4
            && definitions.Values.All(x => x.UID != Skills.SkillType.None && x.IncreaseStep == 1),
            "real Jotunn configs produce distinct native SkillTypes and preserve XP coefficients");
        check(definitions.Values.All(x => x.Identifier != "reddeq.utilitysorcery.skill.utility_sorcery")
            && assembly.GetType("ReddeqsUtilitySorcery.Skills.UtilitySorcerySkill") == null,
            "old shared skill is absent from the compiled registration catalog");
        var mappings = definitions.ToDictionary(x => x.Key, x => x.Value.UID);
        var skills = new SkillService(mappings);
        check(SkillService.ScaleExperience(3f, 1f) == 3f && SkillService.ScaleExperience(3f, 2f) == 6f
            && SkillService.ScaleExperience(3f, 0.5f) == 1.5f && SkillService.ScaleExperience(3f, float.NaN) == 3f,
            "global skill multiplier scales exactly once and preserves default XP");
        foreach (var pair in mappings)
            check(skills.GetSkillType(pair.Key) == pair.Value, "registry resolves exact native skill: " + pair.Key);
        mappings.Clear();
        check(skills.GetSkillType(AbilityIds.Shift) == definitions[AbilityIds.Shift].UID,
            "registry owns a copy so caller mutation cannot redirect XP");
        foreach (var id in new[] { null, "", "missing", "Shift", AbilityIds.DebugSuccess, AbilityIds.DebugRejected })
            check(skills.GetSkillType(id) == Skills.SkillType.None
                && skills.GetLevel(null, id) == 0 && skills.GetNativeProgress(null, id) == null
                && !skills.AddExperience(null, id, 1),
                "unknown/debug ability cannot read another skill or receive XP: " + (id ?? "null"));
        Reject(() => new SkillService(new Dictionary<string, Skills.SkillType>
            { ["shift"] = definitions["shift"].UID, ["telekinesis"] = definitions["shift"].UID }), check,
            "two abilities cannot accidentally share the same native skill");
        Reject(() => new SkillService(new Dictionary<string, Skills.SkillType> { ["shift"] = Skills.SkillType.None }), check,
            "unregistered native skill is rejected");
        Reject(() => new SkillService(new Dictionary<string, Skills.SkillType> { [" "] = definitions["shift"].UID }), check,
            "blank ability key is rejected");
        var empty = new SkillService(new Dictionary<string, Skills.SkillType>());
        check(empty.GetSkillType(AbilityIds.Shift) == Skills.SkillType.None, "zero skill registrations are safe");
        var extended = new SkillService(new Dictionary<string, Skills.SkillType> { ["future_spell"] = (Skills.SkillType)123456 });
        check(extended.GetSkillType("future_spell") == (Skills.SkillType)123456,
            "new ability mappings do not require changes to the skill service");
        check(typeof(SkillService).GetMethod("GetLevel", new[] { typeof(Player) }) == null
            && typeof(SkillService).GetMethod("AddExperience", new[] { typeof(Player), typeof(float) }) == null
            && typeof(AbilityContext).GetProperty("AbilityId").SetMethod == null,
            "skill operations require an explicit ID and the cast context cannot change its identity");

        var native = definitions.ToDictionary(x => x.Key, x => new Skills.Skill(x.Value.ToSkillDef()));
        check(native.Values.All(x => x.m_level == 0 && x.m_accumulator == 0),
            "all actual native Skill objects start with zero level and XP");
        foreach (var id in definitions.Keys)
        {
            var before = native.Where(p => p.Key != id)
                .ToDictionary(p => p.Key, p => (p.Value.m_level, p.Value.m_accumulator));
            var gainRate = Game.m_skillGainRate;
            try
            {
                Game.m_skillGainRate = 1;
                native[id].Raise(0.25f);
                check(native[id].m_accumulator == 0.25f && before.All(p => native[p.Key].m_accumulator == p.Value.m_accumulator && native[p.Key].m_level == p.Value.m_level),
                    "actual native fractional XP changes only the addressed skill: " + id);
                native[id].Raise(1);
                check(native[id].m_level == 1 && before.All(p => native[p.Key].m_level == p.Value.m_level && native[p.Key].m_accumulator == p.Value.m_accumulator),
                    "actual native level-up remains independent: " + id);
            }
            finally { Game.m_skillGainRate = gainRate; }
        }
        foreach (var shiftLevel in new[] { 0f, 50f, 100f })
        foreach (var teleLevel in new[] { 0f, 50f, 100f })
        {
            native[AbilityIds.Shift].m_level = shiftLevel;
            native[AbilityIds.Telekinesis].m_level = teleLevel;
            var shift = ReddeqsUtilitySorcery.Abilities.AbilityBalance.Calculate(AbilityIds.Shift, null, 0, shiftLevel);
            var tele = ReddeqsUtilitySorcery.Abilities.AbilityBalance.Calculate(AbilityIds.Telekinesis, null, 0, teleLevel);
            check(shift.Range == 12 && tele.Range == 22 && tele.ThrowPower == 18,
                "native skill levels cannot change physical power");
            check(Math.Abs(shift.Cost - 8 * (1 - 0.002f * shiftLevel)) < 0.0001f
                && Math.Abs(tele.Drain - (1 - 0.002f * teleLevel)) < 0.0001f,
                "each native skill discounts only its own ability");
        }
        foreach (var level in new[] { 0f, 50f, 100f })
        {
            var values = AbilityBalance.Calculate(AbilityIds.Clairvoyance, null, 0, level);
            var discount = 1 - 0.002f * level;
            check(Math.Abs(values.Cost - 2f * discount) < 0.0001f
                && Math.Abs(values.Drain - 0.5f * discount) < 0.0001f
                && values.Cooldown == 0 && !AbilityBalance.Supports(AbilityIds.Clairvoyance, ModifierIds.AirShift),
                "Clairvoyance skill discounts cost and drain without modifiers or cooldown");
        }
        var savedProgress = skills.GetTotalProgress(native[AbilityIds.Shift]);
        native[AbilityIds.Telekinesis].m_accumulator = 42;
        check(skills.GetTotalProgress(native[AbilityIds.Shift]) == savedProgress,
            "reported cumulative XP is derived from the addressed native skill only");

        NativeSave(check, native);
        var repeated = (IReadOnlyDictionary<string, SkillConfig>)registration.GetMethod("CreateConfigs",
            BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        check(repeated.Count == definitions.Count && repeated.All(pair => definitions[pair.Key].UID == pair.Value.UID),
            "recreating skill definitions preserves the same four native identities");
        DebugCommands(check, assembly, skills);
        SourceContracts(check);
        TranslationContracts(check, definitions);
    }

    private static void NativeSave(Action<bool, string> check, Dictionary<string, Skills.Skill> native)
    {
        // An uninitialized real component avoids Unity's native constructor. Only its
        // managed serialization method is exercised, with the actual native data field.
        // Loading custom types still needs Jotunn's live IsSkillValid hook in Valheim.
        var component = (Skills)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Skills));
        var states = native.Values.ToDictionary(x => x.m_info.m_skill);
        typeof(Skills).GetField("m_skillData", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(component, states);
        var writer = new ZPackage();
        component.Save(writer);
        var reader = new ZPackage(writer.GetArray());
        check(reader.ReadInt() == 2 && reader.ReadInt() == native.Count, "real native Skills.Save writes all custom skill records");
        for (var i = 0; i < native.Count; i++)
        {
            var type = (Skills.SkillType)reader.ReadInt();
            var level = reader.ReadSingle();
            var accumulator = reader.ReadSingle();
            check(states.TryGetValue(type, out var state) && state.m_level == level && state.m_accumulator == accumulator,
                "native save preserves independent SkillType, level and accumulator: " + type);
        }
    }

    private static void Reject(Action action, Action<bool, string> check, string name)
    {
        try { action(); }
        catch (ArgumentException) { check(true, name); return; }
        check(false, name);
    }

    private static void DebugCommands(Action<bool, string> check, Assembly assembly, SkillService skills)
    {
        var parse = assembly.GetType("ReddeqsUtilitySorcery.Debugging.DebugSkillCommand", true)
            .GetMethod("TryParseSkillRequest", BindingFlags.Static | BindingFlags.NonPublic);
        bool Parse(string[] args, string expected = null, float amount = 0)
        {
            var parameters = new object[] { args, skills, null, 0f };
            var valid = (bool)parse.Invoke(null, parameters);
            return expected == null ? !valid : valid && (string)parameters[2] == expected && (float)parameters[3] == amount;
        }
        foreach (var id in new[] { AbilityIds.Clairvoyance, AbilityIds.Shift, AbilityIds.Telekinesis })
        {
            check(Parse(new[] { "level", id }, id) && Parse(new[] { "progress", id }, id)
                && Parse(new[] { "xp", id, "0.25" }, id, 0.25f),
                "actual debug parser accepts explicit level/progress/fractional XP for " + id);
            foreach (var amount in new[] { "0", "-1", "NaN", "Infinity", "1e100", "bad" })
                check(Parse(new[] { "xp", id, amount }), "debug parser rejects invalid XP " + id + "/" + amount);
        }
        foreach (var args in new[] { Array.Empty<string>(), new[] { "level" }, new[] { "xp", "1" },
            new[] { "progress", "missing" }, new[] { "level", "Shift" }, new[] { "xp", "missing", "1" },
            new[] { "xp", AbilityIds.DebugSuccess, "1" }, new[] { "xp", "shift", "1", "extra" },
            new[] { "progress", "shift", "extra" } })
            check(Parse(args), "actual debug parser rejects ambiguous/unknown command: " + string.Join(" ", args));
    }

    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
        return root?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    // Unity Player/session execution needs the game. These source integration checks
    // supplement managed behavior tests; they do not claim live RPC/teleport coverage.
    private static void SourceContracts(Action<bool, string> check)
    {
        var root = Root();
        string Read(string file) => File.ReadAllText(Path.Combine(root, "src", file));
        var registration = Read("Skills/AbilitySkills.cs");
        check(registration.IndexOf("GetSkill(entry.Value.Identifier)", StringComparison.Ordinal)
            < registration.IndexOf("AddSkill(entry.Value)", StringComparison.Ordinal)
            && registration.Contains("existing != null ? existing.m_skill"),
            "registration reuses existing native definitions before adding: repeat/partial initialization safe");
        var context = Read("Abilities/AbilityContext.cs");
        check(context.Contains("Skills.GetLevel(Player, AbilityId)") && context.Contains("Skills.AddExperience(Player, AbilityId, amount)"),
            "cast context routes both level and XP through its immutable ability ID");
        var controller = Read("Abilities/AbilityController.cs");
        check(controller.Contains("new AbilityContext(player, skills, ability.Definition.Id)")
            && controller.IndexOf("if (!result.Success) return result;", controller.IndexOf("var result = ability.Execute", StringComparison.Ordinal), StringComparison.Ordinal)
            < controller.IndexOf("context.AddExperience(settings.SkillGain)", StringComparison.Ordinal),
            "controller grants XP only after the executed ability succeeds, using its captured identity");
        check(!Read("Debugging/DebugAbility.cs").Contains("IAbilityCastSettings")
            && !Read("Debugging/DebugAbility.cs").Contains("AddExperience("),
            "debug no-op abilities introduce no real skill XP award");
        var shift = Read("Abilities/Shift/ShiftAbility.cs");
        check(shift.Contains("AbilityBalanceRuntime.Get(context.Player, AbilityIds.Shift)") && !shift.Contains("SelectedAbility"),
            "ordinary/air/offensive Shift share the owner-specific power calculation");
        check(Read("Abilities/Shift/DefensiveShiftController.cs").Contains("AbilityBalanceRuntime.Get(player, AbilityIds.Shift"),
            "defensive costs and cooldown use Shift power and its cost-only native skill");
        var reserveService = Read("Abilities/Shift/DefensiveShiftService.cs");
        check(reserveService.Contains("AbilityBalanceRuntime.Get(player, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift).Reserve"),
            "passive reservation uses shared power and skill discount");
        var defense = Read("Abilities/Shift/DefensiveShiftController.cs");
        check(defense.Contains("var gain = service.Balance.ShiftSkillGain.Value;")
            && defense.Contains("gain > 0f && !service.Skills.AddExperience(player, AbilityIds.Shift, gain)"),
            "defensive activations share ordinary Shift XP configuration and explicit skill identity");
        var passiveStart = defense.IndexOf("internal bool TryPrevent", StringComparison.Ordinal);
        var activeDefense = defense.Substring(0, passiveStart);
        var passiveDefense = defense.Substring(passiveStart);
        foreach (var path in new[] { activeDefense, passiveDefense })
            check(path.IndexOf("if (!teleport.Execute", StringComparison.Ordinal) < path.IndexOf("AwardShiftExperience();", StringComparison.Ordinal)
                && path.IndexOf("AwardShiftExperience();", StringComparison.Ordinal) >= 0,
                "defensive XP is awarded after successful teleport, outside rejected paths");
        check(passiveDefense.IndexOf("lastPassiveFrame = Time.frameCount;", StringComparison.Ordinal)
            < passiveDefense.IndexOf("AwardShiftExperience();", StringComparison.Ordinal),
            "passive activation guard is committed before XP can refresh skill-dependent state");
        check(Read("Abilities/Shift/DefensiveShiftHooks.cs").Contains("IsSkillForAbility(skillType, AbilityIds.Shift)"),
            "only Shift skill gain triggers passive reserve refresh");
        var session = Read("Abilities/Telekinesis/TelekinesisSession.cs");
        check(session.Contains("skills.GetLevel(player, AbilityId)") && session.Contains("skills.AddExperience(player, AbilityId, xp)")
            && !session.Contains("SelectedAbility") && session.Contains("HoldExperience(heldSeconds"),
            "holding level/XP use session identity and preserve held-time cap independent of UI");
        check(session.IndexOf("if (ended) return;", StringComparison.Ordinal) < session.IndexOf("skills.AddExperience", StringComparison.Ordinal)
            && session.IndexOf("ended = true;", StringComparison.Ordinal) < session.IndexOf("skills.AddExperience", StringComparison.Ordinal),
            "repeated/interrupted session completion cannot grant hold XP twice");
        var launch = Read("Abilities/Telekinesis/TelekinesisThrowController.cs");
        check(launch.Contains("AbilityBalanceRuntime.Power(player, AbilityIds.Telekinesis)")
            && launch.Contains("skills.AddExperience(player, AbilityIds.Telekinesis, skillGain)")
            && launch.IndexOf("target.ApplyImpulse(impulse)", StringComparison.Ordinal) < launch.IndexOf("skills.AddExperience", StringComparison.Ordinal),
            "throw level and successful-impulse XP are explicitly Telekinesis");
        check(session.Contains("launched = true;") && session.Contains("return AbilityResult.Failed(AbilityFailure.Pending);")
            && launch.Contains("TelekinesisImpactHandler.Find(target.Body)"),
            "throw preserves session termination and active-flight duplicate rejection guards");
        var all = string.Join("\n", Directory.GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));
        check(!all.Contains("reddeq.utilitysorcery.skill.utility_sorcery")
            && !all.Contains("reddequs_skill_utility_sorcery"), "no legacy common skill identifier/token remains in production");
        var mark = Read("Progression/SorceryAwakeningService.cs");
        check(!mark.Contains("SkillService") && !mark.Contains("GetLevel(") && !mark.Contains("AddExperience(")
            && !mark.Contains("SetMaxEitr"), "permanent Mark never modifies vanilla Eitr");
        var data = SorceryDataCodec.Serialize(new PlayerSorceryData { version = 3 });
        check(!data.Contains("skillLevel", StringComparison.OrdinalIgnoreCase)
            && !data.Contains("experience", StringComparison.OrdinalIgnoreCase)
            && !data.Contains("accumulator", StringComparison.OrdinalIgnoreCase),
            "mod character JSON contains no duplicate skill level/XP counters");
    }

    private static void TranslationContracts(Action<bool, string> check, IReadOnlyDictionary<string, SkillConfig> configs)
    {
        foreach (var language in new[] { "Russian", "English" })
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "Translations", language, "core.json")));
            foreach (var config in configs.Values)
                check(json.RootElement.GetProperty(config.Name.TrimStart('$')).GetString()?.Length > 0
                    && json.RootElement.GetProperty(config.Description.TrimStart('$')).GetString()?.Length > 0,
                    "native skill name/description have real translations: " + language + "/" + config.Identifier);
        }
    }
}
