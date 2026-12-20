using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using ReddeqsUtilitySorcery.UI;

internal static class ConcentrationCleanupChecks
{
    internal static void Run(Action<bool, string> check)
    {
        using var assembly = AssemblyDefinition.ReadAssembly(typeof(AbilityController).Assembly.Location);
        var types = assembly.MainModule.GetTypes().ToArray();
        var names = types.SelectMany(t => t.Fields.Select(f => f.Name).Concat(t.Properties.Select(p => p.Name))
            .Concat(t.Methods.Select(m => m.Name))).ToArray();
        foreach (var legacy in new[] { "EitrCost", "EitrSpent", "LastEitrSpent", "EitrReserve", "MarkEitrBonus", "InsufficientEitr",
            "EitrPerSecondAtSkill100", "ControlForceMultiplierAtSkill100", "MaximumMarkLevel" })
            check(!names.Any(n => n.Contains(legacy, StringComparison.Ordinal)), "Cleanup: obsolete member absent " + legacy);
        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".cfg"), false) { SaveOnConfigSet = false };
        _ = new ModConfig(file); _ = new TelekinesisConfig(file); _ = new DefensiveShiftConfig(file); _ = new OffensiveShiftConfig(file);
        _ = new QuickThrowConfig(file); _ = new ImpulseConfig(file); _ = new RecallConfig(file); _ = new SuspensionConfig(file);
        _ = new LevelProgressionRules(file);
        check(!file.Any(p => p.Key.Key.Contains("Eitr") || p.Key.Key.Contains("AtSkill") || p.Key.Key.Contains("MinSkill")
            || p.Key.Key.Contains("MaxSkill") || p.Key.Key.StartsWith("MaximumMark") || p.Key.Key.StartsWith("MaximumAbility")
            || p.Key.Key.StartsWith("MaximumModifier")), "Cleanup: Configuration Manager has no obsolete economy or configurable level caps");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
        foreach (var language in new[] { "English", "Russian" })
        {
            var text = string.Join("\n", Directory.GetFiles(Path.Combine(root.FullName, "Translations", language), "*.json").Select(File.ReadAllText));
            check(!text.Contains("eitr", StringComparison.OrdinalIgnoreCase) && !text.Contains("эйтр", StringComparison.OrdinalIgnoreCase),
                "Cleanup: no obsolete ability resource text or tokens " + language);
        }
        var hud = types.Single(t => t.Name == "ConcentrationHud").Methods.Single(m => m.Name == "DisplayedNumber");
        check(hud.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "FloorToInt")
            && !hud.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "CeilToInt"), "HUD: only displayed number rounds down");
        foreach (var sample in new[] { (4.99f, 4), (5f, 5), (5.99f, 5), (19.99f, 19), (20f, 20) })
            check(ConcentrationHud.DisplayedNumber(sample.Item1) == sample.Item2, "HUD: native display rounding " + sample);
        check(ConcentrationHud.DisplayedNumber(2147483648f) == 2147483648L, "HUD: large Mark capacity cannot overflow the displayed integer");
        var hudType = types.Single(t => t.Name == "ConcentrationHud");
        var lateUpdate = hudType.Methods.Single(m => m.Name == "LateUpdate");
        check(lateUpdate.Body.Instructions.Any(i => i.Operand is FieldReference f && f.DeclaringType.Name == "Hud" && f.Name == "m_adrenalineBarFast"),
            "HUD: concentration placement reads the native adrenaline row");
        var below = typeof(ConcentrationHud).GetMethod("ContentPositionBelow",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        check(below != null, "HUD: row placement helper exists");
        var nativeRow = (Vector2)below.Invoke(null, new object[] { new Vector2(0f, 0f), new Vector2(0f, -22.7f) });
        check(Mathf.Abs(nativeRow.y + 45.4f) < 0.01f && nativeRow.y < -22.7f,
            "HUD: concentration sits one native pitch below adrenaline");
        var flat = (Vector2)below.Invoke(null, new object[] { new Vector2(3f, 7f), new Vector2(3f, 7f) });
        check(flat == new Vector2(3f, 7f), "HUD: zero pitch does not drift");
        var physics = types.Single(t => t.Name == "TelekinesisPhysicsController");
        check(!physics.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference m && (m.Name.Contains("angularVelocity") || m.Name.Contains("AddTorque") || m.Name == "GetLevel")),
            "Physics: no invented angular controller or skill force bonus");
        var server = types.Single(t => t.Name == "TelekinesisServer");
        bool Calls(MethodDefinition method, string type, string name) => method.HasBody && method.Body.Instructions
            .Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == type && m.Name == name);
        check(Calls(server.Methods.Single(m => m.Name == "Acquire"), "TelekinesisPowerState", "TryRead")
            && Calls(server.Methods.Single(m => m.Name == "Valid"), "TelekinesisPowerState", "TryRead")
            && Calls(server.Methods.Single(m => m.Name == "Acquire"), "TelekinesisServer", "Identity"),
            "Network: initial and continuing range require authorized bounded character power");
        var impact = types.Single(t => t.Name == "TelekinesisImpactHandler");
        check(Calls(impact.Methods.Single(m => m.Name == "Initialize"), "Rigidbody", "set_maxLinearVelocity")
            && Calls(impact.Methods.Single(m => m.Name == "RestorePhysics"), "Rigidbody", "set_maxLinearVelocity"),
            "Physics: native speed ceiling is raised for launch and restored on cleanup");
    }
}
