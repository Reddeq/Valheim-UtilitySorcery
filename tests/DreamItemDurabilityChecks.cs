using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamItemDurabilityChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var proposed in new[] { 74f, 1f, 0f, -10f })
        {
            check(DreamItemDurability.AfterWear(75f, proposed, true) == 75f, "Dream wear preserves exact existing durability: " + proposed);
            check(DreamItemDurability.AfterWear(75f, proposed, false) == proposed, "Ordinary wear keeps the native value: " + proposed);
        }
        check(DreamItemDurability.AfterWear(75, 100, true) == 100 && DreamItemDurability.AfterWear(75, 75, true) == 75,
            "Durability increases and unchanged writes are preserved");
        check(DreamItemDurability.AfterWear(0, 0, true) == 0, "Disabling wear does not silently repair an already broken item");
        var item = new ItemDrop.ItemData { m_quality = 1, m_stack = 1, m_durability = 25,
            m_shared = new ItemDrop.ItemData.SharedData { m_useDurability = true, m_maxDurability = 100, m_durabilityPerLevel = 50, m_maxQuality = 4, m_destroyBroken = true } };
        check(!DreamItemDurability.IsDreamItem(item), "Untagged world equipment keeps ordinary wear");
        item.m_customData[DreamItemBoundary.ItemTag] = "invalid";
        check(!DreamItemDurability.IsDreamItem(item), "Malformed run identity does not disable world-item wear");
        item.m_customData[DreamItemBoundary.ItemTag] = Guid.NewGuid().ToString("N");
        check(DreamItemDurability.IsDreamItem(item) && !TelekinesisItemImpact.Apply(item, 1000, null) && item.m_durability == 25 && item.m_stack == 1,
            "Authoritative telekinesis settlement preserves tagged dream equipment without a local player context");
        check(DreamUpgradeRules.UpgradeItem(item) && item.m_quality == 2 && item.m_durability == 37.5f && item.m_shared.m_useDurability,
            "Dream craftsman still increases quality and scales existing durability without shared-prefab changes");
        var config = new TelekinesisConfig(new ConfigFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".cfg"), false));
        item.m_customData.Clear(); item.m_durability = 1;
        check(TelekinesisItemImpact.Apply(item, 1000, config) && item.m_durability == 0,
            "Ordinary telekinesis equipment can still wear out and break");
        item.m_customData[DreamItemBoundary.ItemTag] = Guid.NewGuid().ToString("N");
        item.m_shared.m_useDurability = false; item.m_stack = 10;
        TelekinesisItemImpact.Apply(item, 1000, config);
        check(item.m_stack < 10, "Dream tag does not disable telekinesis stack consumption for non-durable items");

        using var game = AssemblyDefinition.ReadAssembly(typeof(Player).Assembly.Location);
        var codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType == typeof(OpCode))
            .Select(f => (OpCode)f.GetValue(null)).ToDictionary(o => o.Value);
        var targets = DreamItemDurability.TargetMethods().ToArray();
        check(targets.Length == 9 && targets.All(m => m != null) && targets.Distinct().Count() == 9,
            "All nine audited wear methods resolve against installed Valheim assemblies");
        int total = 0;
        foreach (var target in targets)
        {
            var method = game.MainModule.Types.Single(t => t.Name == target.DeclaringType.Name).Methods.Single(m => m.Name == target.Name);
            var input = method.Body.Instructions.Select(i => new CodeInstruction(codes[i.OpCode.Value],
                i.Operand is FieldReference field ? target.Module.ResolveField(field.MetadataToken.ToInt32()) : i.Operand)).ToArray();
            var output = DreamItemDurability.Transpiler(input, target).ToArray();
            int expected = target.Name == "UpdatePlacement" ? 2 : 1;
            bool Store(CodeInstruction i) => i.opcode == OpCodes.Stfld && i.operand is FieldInfo f && f.Name == "m_durability" && f.DeclaringType == typeof(ItemDrop.ItemData);
            int writes = output.Count(i => i.opcode == OpCodes.Call && i.operand is MethodInfo m && m.Name == "WriteDurability");
            check(input.Count(Store) == expected && writes == expected && !output.Any(Store),
                "Actual transpiler guards every native durability store: " + target.DeclaringType.Name + "." + target.Name);
            check(output.Where(i => i.operand is FieldInfo f && f.Name == "m_character" && f.DeclaringType == typeof(Attack)).Count()
                == input.Where(i => i.operand is FieldInfo f && f.Name == "m_character" && f.DeclaringType == typeof(Attack)).Count()
                    + (target.DeclaringType == typeof(Attack) ? expected : 0),
                "Guard receives the native actor without suppressing the action: " + target.Name);
            total += writes;
        }
        check(total == 10, "Combat, shield, armor, passive equipment drain, placement and tool repair writes are covered");
        var nativeStore = new CodeInstruction(OpCodes.Stfld, typeof(ItemDrop.ItemData).GetField("m_durability"));
        // Use the actual Harmony label collection without introducing a Mono-only
        // Reflection.Emit reference into the netstandard mod project.
        var labels = (IList)typeof(CodeInstruction).GetField("labels").GetValue(nativeStore);
        labels.Add(Activator.CreateInstance(labels.GetType().GetGenericArguments()[0]));
        nativeStore.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
        nativeStore.blocks.Add(new ExceptionBlock(ExceptionBlockType.EndExceptionBlock));
        var rewritten = DreamItemDurability.Transpiler(new[] { nativeStore }, targets[0]).ToArray();
        check(((IList)typeof(CodeInstruction).GetField("labels").GetValue(rewritten[0])).Count == 1
            && rewritten[0].blocks.Single().blockType == ExceptionBlockType.BeginExceptionBlock
            && rewritten.Last().blocks.Single().blockType == ExceptionBlockType.EndExceptionBlock,
            "Replacement preserves branch targets and exception-region boundaries across the owner load and write");
        try { DreamItemDurability.Transpiler(Array.Empty<CodeInstruction>(), targets[0]).ToArray(); throw new Exception("Missing native write accepted"); }
        catch (InvalidOperationException) { check(true, "Unsupported native wear layout fails explicitly instead of silently leaving wear enabled"); }

        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamItemDurability).Assembly.Location);
        var helper = mod.MainModule.Types.Single(t => t.Name == "DreamItemDurability").Methods.Single(m => m.Name == "WriteDurability");
        check(helper.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "IsDreamInventory"),
            "Native writes are scoped to the current dream character, independently of coordinates and world modifiers");
    }
}
