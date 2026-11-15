using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamItemBoundaryChecks
{
    private const string Run = "1234567890abcdef1234567890abcdef", Other = "abcdef1234567890abcdef1234567890";
    private static ItemDrop.ItemData Item(int count = 1) => new ItemDrop.ItemData { m_stack = count, m_quality = 1,
        m_shared = new ItemDrop.ItemData.SharedData { m_name = "Uncatalogued_Mod_Item", m_maxStackSize = 20, m_maxQuality = 1 } };

    internal static void RunChecks(Action<bool, string> check)
    {
        var ordinary = Item();
        check(DreamItemProvenance.Classify(ordinary, Run) == DreamItemOrigin.Ordinary && !DreamItemBoundary.Admit(Run, ordinary)
            && DreamItemBoundary.Admit(null, ordinary), "Ordinary items remain ordinary and cannot enter a dream through AddItem");
        var item = Item(10); item.m_customData["mod.property"] = "keep";
        check(DreamItemProvenance.Establish(item, Run, "verified-native-factory")
            && DreamItemProvenance.Classify(item, Run) == DreamItemOrigin.Pending && !item.m_customData.ContainsKey(DreamItemBoundary.ItemTag),
            "A confirmed factory creates pending provenance without a prefab whitelist or immediate tag rewrite");
        check(DreamItemBoundary.Admit(Run, item) && DreamItemProvenance.Classify(item, Run) == DreamItemOrigin.Current
            && item.m_customData["mod.property"] == "keep", "Verified uncatalogued items receive their RunId before inventory insertion");
        check(!DreamItemBoundary.Admit(null, item) && !DreamItemBoundary.Admit(Other, item), "Current dream items cannot be exported or transferred to another run");

        var foreign = Item(); DreamItemProvenance.Establish(foreign, Other, "other-factory"); DreamItemProvenance.Complete(foreign, Other);
        check(DreamItemProvenance.Classify(foreign, Run) == DreamItemOrigin.Other && !DreamItemBoundary.Admit(Run, foreign), "A proven item from another dream is rejected");
        foreach (var tag in new[] { Run, Other, "", "invalid" })
        {
            var forged = Item(); forged.m_customData[DreamItemBoundary.ItemTag] = tag;
            check(DreamItemProvenance.Classify(forged, Run) == DreamItemOrigin.Invalid && !DreamItemBoundary.Admit(Run, forged)
                && !DreamItemBoundary.Admit(null, forged), "A serialized tag alone is not runtime evidence: " + tag);
        }
        var brokenMetadata = Item(); brokenMetadata.m_customData = null;
        check(DreamItemProvenance.Classify(brokenMetadata, Run) == DreamItemOrigin.Invalid
            && !DreamItemBoundary.Admit(Run, brokenMetadata), "Missing metadata is rejected locally instead of throwing while tagging the entire inventory");
        var conflict = Item(); DreamItemProvenance.Establish(conflict, Run, "verified-native-factory");
        conflict.m_customData[DreamItemBoundary.ItemTag] = Other;
        check(!DreamItemBoundary.Admit(Run, conflict) && !DreamItemProvenance.Establish(conflict, Run, "network-pickup")
            && conflict.m_customData[DreamItemBoundary.ItemTag] == Other, "Conflicting metadata is never overwritten to make an item legal");

        var split = item.Clone(); split.m_stack = 3; item.m_stack -= split.m_stack;
        check(DreamItemProvenance.Copy(item, split) && DreamItemBoundary.Admit(Run, split)
            && split.m_customData["mod.property"] == "keep" && item.m_stack + split.m_stack == 10,
            "Native Clone and a legal split retain independent metadata, provenance and total quantity");
        var inventory = new Inventory("Dream native stack checks", null, 8, 4);
        check(inventory.AddItem(item) && inventory.AddItem(split) && inventory.GetAllItems().Sum(i => i.m_stack) == 10
            && inventory.GetAllItems().All(i => i.m_customData[DreamItemBoundary.ItemTag] == Run), "Real native stacking preserves RunId and quantity without a replacement reward");
        var carried = inventory.GetAllItems().Single();
        check(inventory.RemoveItem(carried, 1) && carried.m_stack == 9 && DreamItemProvenance.Classify(carried, Run) == DreamItemOrigin.Current,
            "Native one-unit consumption retains the remaining stack's provenance");
        var dropCopy = carried.Clone(); DreamItemProvenance.Copy(carried, dropCopy);
        check(inventory.RemoveItem(carried) && DreamItemProvenance.EstablishWorld(dropCopy, Run, 1, 2)
            && DreamItemBoundary.Admit(Run, dropCopy, floor: 1, revision: 2) && inventory.AddItem(dropCopy)
            && inventory.NrOfItems() == 1 && inventory.GetAllItems().Sum(i => i.m_stack) == 9,
            "Drop and re-pickup transfer the native stack once without loss or another grant");
        DreamItemProvenance.ValidateInventory(inventory, Run, 1, 2);
        check(DreamItemBoundary.Admit(Run, dropCopy), "Successful insertion promotes a proven world drop to carried inventory");
        var rawClone = ordinary.Clone(); DreamItemProvenance.Establish(rawClone, Run, "provisional-constructor");
        check(!DreamItemProvenance.Copy(ordinary, rawClone) && !DreamItemBoundary.Admit(Run, rawClone),
            "Cloning an ordinary inventory item cannot inherit a factory constructor's provisional permission");

        var saved = new ZPackage(); item.Save(saved); saved.SetPos(0);
        var restored = ItemDrop.ItemData.Load(saved, (global::Version.Item)110).Item2;
        check(!DreamItemBoundary.Admit(Run, restored), "Deserialization alone does not make a caller-supplied item trusted");
        var accepted = new Inventory("Accepted checkpoint", null, 8, 4); accepted.GetAllItems().Add(restored);
        DreamItemProvenance.AcceptSnapshot(accepted, Run);
        check(DreamItemBoundary.Admit(Run, restored) && restored.m_customData["mod.property"] == "keep" && restored.m_stack == item.m_stack,
            "An accepted native checkpoint restores provenance and item data without a new persisted format");
        var pending = Item(); DreamItemProvenance.Establish(pending, Run, "factory");
        var invalid = Item(); invalid.m_customData[DreamItemBoundary.ItemTag] = Other;
        var damaged = new Inventory("Rejected checkpoint", null, 8, 4); damaged.GetAllItems().AddRange(new[] { pending, invalid });
        try { DreamItemProvenance.ValidateInventory(damaged, Run); throw new Exception("Injected item accepted"); }
        catch (InvalidDataException error)
        {
            check(error.Message.Contains("source=") && error.Message.Contains("prefab=") && error.Message.Contains("run=" + Run)
                && error.Message.Contains("floor=") && error.Message.Contains("operation=") && error.Message.Contains("stage=") && error.Message.Contains("rejected="),
                "Rejected candidate reports source, prefab, run, floor, operation, stage and invariant");
        }
        check(!pending.m_customData.ContainsKey(DreamItemBoundary.ItemTag) && invalid.m_customData[DreamItemBoundary.ItemTag] == Other && damaged.NrOfItems() == 2,
            "Whole-inventory validation fails before tagging or deleting any item");
        try { DreamItemProvenance.AcceptSnapshot(damaged, Run); throw new Exception("Conflicting snapshot accepted"); }
        catch (InvalidDataException) { check(invalid.m_customData[DreamItemBoundary.ItemTag] == Other, "Even an accepted-snapshot path cannot repair a conflicting run label"); }

        var fragment = Item(); DreamItemProvenance.Establish(fragment, Run, "native-factory");
        check(!DreamItemBoundary.Admit(Run, fragment, fragment: true), "A generic factory cannot mint dream fragments");
        DreamItemProvenance.Establish(fragment, Run, "server-reward", true);
        check(DreamItemBoundary.Admit(Run, fragment, fragment: true), "Confirmed server rewards retain their explicit fragment authority");
        var fragmentSplit = fragment.Clone(); DreamItemProvenance.Copy(fragment, fragmentSplit);
        check(DreamItemBoundary.Admit(Run, fragmentSplit, fragment: true), "Native splitting preserves confirmed fragment provenance without a new grant");

        check(DreamItemProvenance.OrdinaryWorld(null, 0, 0) && !DreamItemProvenance.OrdinaryWorld(null, 1, 0), "Partial world stamps are not ordinary objects");
        check(DreamItemProvenance.CanStamp(null, 0, 0, Run, 1, 2) && DreamItemProvenance.CanStamp(Run, 1, 2, Run, 1, 2),
            "A clean new object can be stamped and the exact same factory can repeat its tagging");
        foreach (var data in new[] { (Other, 1, 2), (Run, 2, 2), (Run, 1, 3), ("bad", 1, 2), ("", 1, 0) })
            check(!DreamItemProvenance.CanStamp(data.Item1, data.Item2, data.Item3, Run, 1, 2), "A factory cannot rewrite a foreign, stale or contradictory world stamp: " + data);
        var world = Item();
        check(DreamItemProvenance.EstablishWorld(world, Run, 1, 2) && !DreamItemBoundary.Admit(Run, world, floor: 2, revision: 3)
            && DreamItemBoundary.Admit(Run, world, floor: 1, revision: 2), "A proven world item still requires the exact active floor and revision");
        var worldClone = world.Clone(); DreamItemProvenance.Copy(world, worldClone);
        check(!DreamItemBoundary.Admit(Run, worldClone, floor: 1, revision: 3), "Cloning a world item preserves its phase instead of laundering a stale object");
        var resume = new Inventory("Resumed carried item", null, 8, 4); resume.GetAllItems().Add(worldClone);
        DreamItemProvenance.AcceptSnapshot(resume, Run);
        check(DreamItemBoundary.Admit(Run, worldClone), "Accepted carried inventory remains legal after a floor transition or restart");
        var untaggedBadWorld = Item();
        check(!DreamItemProvenance.ObserveWorldRead(untaggedBadWorld, Run, 0, 0, false)
            && !DreamItemBoundary.Admit(Run, untaggedBadWorld) && !DreamItemBoundary.Admit(null, untaggedBadWorld),
            "Malformed world metadata cannot become an ordinary item merely by omitting its ItemData label");
        var badWorldClone = untaggedBadWorld.Clone(); DreamItemProvenance.Copy(untaggedBadWorld, badWorldClone);
        check(DreamItemProvenance.Classify(badWorldClone, Run) == DreamItemOrigin.Invalid, "A clone cannot erase invalid network-source evidence");
        var ordinaryRead = Item(); DreamItemProvenance.Establish(ordinaryRead, Run, "provisional-constructor");
        check(DreamItemProvenance.ObserveWorldRead(ordinaryRead, null, 0, 0, false)
            && !DreamItemBoundary.Admit(Run, ordinaryRead), "Reading an ordinary object's data clears provisional factory authority");

        var first = new DreamSpawnScope.Stamp { Id = Run, Floor = 1, Revision = 2,
            Bounds = new DreamVolume { min = new DreamPoint { x = -1, y = -1, z = -1 }, max = new DreamPoint { x = 1, y = 1, z = 1 } } };
        var malformed = first; malformed.Bounds = new DreamVolume();
        check(!malformed.Valid, "A zero/absent world volume cannot serve as a verified source");
        malformed = first; malformed.Origin = new UnityEngine.Vector3(float.NaN, 0, 0);
        check(!malformed.Valid, "A non-finite world origin cannot serve as a verified source");
        var previous = DreamSpawnScope.Begin(first); var nested = DreamSpawnScope.Begin(default);
        check(!DreamSpawnScope.Current.Valid, "An unrelated nested factory clears inherited authorization");
        DreamSpawnScope.End(nested); check(DreamSpawnScope.Current.Id == Run, "Delayed corpse factory can restore the source stamp for its own resume");
        DreamSpawnScope.End(previous); check(!DreamSpawnScope.Current.Valid, "Factory completion releases transient authority without per-frame scanning");
        var serverWorldItem = Item(); DreamItemProvenance.EstablishWorld(serverWorldItem, first);
        var serverSplit = serverWorldItem.Clone(); DreamItemProvenance.Copy(serverWorldItem, serverSplit);
        check(DreamSpawnScope.ItemSource(serverSplit).Id == Run && DreamSpawnScope.ItemSource(serverSplit).Revision == 2,
            "A dedicated-server world split retains full source evidence without a local character or active factory");

        check(DreamWorldItemStacking.Allowed(Item(), default, Item(), default), "Ordinary world auto-stacking retains vanilla compatibility");
        var dropped = Item(); var secondDrop = Item();
        check(DreamWorldItemStacking.Allowed(dropped, first, secondDrop, first)
            && DreamItemProvenance.Classify(dropped, Run) == DreamItemOrigin.Current,
            "Two verified current-floor drops can still auto-stack without a prefab-specific exception");
        check(!DreamWorldItemStacking.Allowed(dropped, first, Item(), default)
            && !DreamWorldItemStacking.Allowed(Item(), default, dropped, first), "World auto-stacking cannot absorb ordinary items into a dream or vice versa");
        foreach (var scope in new[] { (Other, 1, 2), (Run, 2, 2), (Run, 1, 3) })
        {
            var otherWorld = first; otherWorld.Id = scope.Item1; otherWorld.Floor = scope.Item2; otherWorld.Revision = scope.Item3;
            check(!DreamWorldItemStacking.Allowed(dropped, first, Item(), otherWorld), "World auto-stacking rejects another run, floor or revision: " + scope);
        }
        var badDrop = Item(); badDrop.m_customData[DreamItemBoundary.ItemTag] = Other;
        check(!DreamWorldItemStacking.Allowed(dropped, first, badDrop, first)
            && badDrop.m_customData[DreamItemBoundary.ItemTag] == Other, "A compatible world tuple cannot overwrite contradictory ItemData during auto-stack");

        var factoryTarget = new Inventory("Native creation", null, 8, 4); DreamItemBoundary.Bind(factoryTarget, Run);
        var createGuard = typeof(DreamItemBoundary).GetMethod("CanCreate", BindingFlags.NonPublic | BindingFlags.Static);
        bool Create(params object[] args) => (bool)createGuard.Invoke(null, new object[] { factoryTarget, args });
        check(!Create("Never_Catalogued_Mod_Prefab"), "Prefab creation cannot use the destination inventory alone as authorization");
        previous = DreamSpawnScope.Begin(first);
        check(Create("Never_Catalogued_Mod_Prefab") && !Create(DreamFragments.Prefab),
            "The production native-creation guard accepts an unknown prefab from a verified source but keeps fragment creation closed");
        check(!Create(123, new Dictionary<string, string> { [DreamItemBoundary.ItemTag] = Other }),
            "Private serialized AddItem overloads reject foreign metadata before constructing items");
        DreamSpawnScope.End(previous);
        var full = new Inventory("Full ordinary cells", null, 1, 1);
        var blocker = Item(20); DreamItemProvenance.Establish(blocker, Run, "factory"); DreamItemProvenance.Complete(blocker, Run); full.AddItem(blocker);
        var overflow = Item(1); overflow.m_shared = new ItemDrop.ItemData.SharedData { m_name = "different", m_maxStackSize = 1 };
        DreamItemProvenance.Establish(overflow, Run, "factory");
        // Native AddItem's failure path logs through Unity; check the same real
        // capacity predicate used by grants without invoking engine-only logging.
        check(DreamItemBoundary.Admit(Run, overflow) && !full.CanAddItem(overflow, 1) && full.NrOfItems() == 1 && overflow.m_stack == 1,
            "A legal grant with no room fails capacity validation without deleting or replacing items");
        var worldContainer = new Inventory("World container", null, 8, 4); var stored = Item();
        DreamItemProvenance.EstablishWorld(stored, Run, 1, 2); worldContainer.GetAllItems().Add(stored);
        DreamItemProvenance.ValidateInventory(worldContainer, Run, 1, 2, true);
        check(!DreamItemBoundary.Admit(Run, stored, floor: 2, revision: 3),
            "Container Changed keeps world provenance instead of laundering it into a carried item");

        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamItemProvenance).Assembly.Location);
        using var game = AssemblyDefinition.ReadAssembly(typeof(ItemDrop).Assembly.Location);
        var nativeMerge = game.MainModule.Types.Single(t => t.Name == "ItemDrop").Methods.Single(m => m.Name == "AutoStackItems");
        var opcodes = typeof(System.Reflection.Emit.OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(System.Reflection.Emit.OpCode)).Select(f => (System.Reflection.Emit.OpCode)f.GetValue(null)).ToDictionary(o => o.Value);
        var mergeInput = nativeMerge.Body.Instructions.Select(i => new HarmonyLib.CodeInstruction(opcodes[i.OpCode.Value],
            i.Operand is MethodReference method ? typeof(ItemDrop).Module.ResolveMethod(method.MetadataToken.ToInt32()) : i.Operand)).ToArray();
        var runtimeMerge = typeof(ItemDrop).GetMethod("AutoStackItems", BindingFlags.NonPublic | BindingFlags.Instance);
        var mergeOutput = DreamWorldItemStacking.Transpiler(mergeInput, runtimeMerge).ToArray();
        check(mergeOutput.Count(i => i.operand is MethodInfo m && m.DeclaringType == typeof(DreamWorldItemStacking)) == 1
            && mergeInput.Count(i => i.operand is MethodInfo m && m.Name == "Destroy") == mergeOutput.Count(i => i.operand is MethodInfo m && m.Name == "Destroy"),
            "Actual installed auto-stack IL gains one provenance comparison without replacing native absorption/destruction");
        int compareAt = Array.FindIndex(mergeOutput, i => i.operand is MethodInfo m && m.DeclaringType == typeof(DreamWorldItemStacking));
        check(mergeOutput[compareAt - 1].opcode == System.Reflection.Emit.OpCodes.Ldloc_S && mergeOutput[compareAt - 1].operand is byte slot
            && slot == runtimeMerge.GetMethodBody().LocalVariables.Single(v => v.LocalType == typeof(ItemDrop)).LocalIndex,
            "Auto-stack comparison loads the verified ItemDrop local with the correct inline-variable operand width");
        var boundary = mod.MainModule.Types.Single(t => t.Name == "DreamItemBoundary");
        MethodReference[] Calls(MethodDefinition m) => m.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(Calls(boundary.Methods.Single(m => m.Name == "TagInventory")).Any(m => m.Name == "ValidateInventory")
            && !Calls(boundary.Methods.Single(m => m.Name == "TagInventory")).Any(m => m.Name == "set_Item"),
            "Changed validates evidence instead of unconditionally overwriting every item's tag");
        check(Calls(boundary.NestedTypes.Single(t => t.Name == "InventoryChanged").Methods.Single(m => m.Name == "Prefix"))
            .Any(m => m.Name == "TagInventory"), "Pending evidence and conflicts are resolved before synchronous Changed/save callbacks, not afterward");
        var context = mod.MainModule.Types.Single(t => t.Name == "DreamCharacterContext");
        check(Calls(context.Methods.Single(m => m.Name == "Capture")).Any(m => m.Name == "TagInventory")
            && new[] { "Enter", "InstallEconomyInventory" }.All(n => Calls(context.Methods.Single(m => m.Name == n)).Any(m => m.Name == "AcceptSnapshot")),
            "Entry/resume and confirmed transactions explicitly establish provenance; capture checks it before saving");
        var decode = context.Methods.Single(m => m.Name == "DecodeInventory");
        check(Calls(decode).Any(m => m.Name == "NrOfItems") && decode.Body.Instructions.Any(i => i.Operand is string s && s.Contains("prefab is missing; checkpoint preserved")),
            "Removing a mod prefab still rejects incomplete decoding and preserves the prior checkpoint");
        var itemAdd = boundary.NestedTypes.Single(t => t.Name == "Add");
        var create = boundary.NestedTypes.Single(t => t.Name == "CreateItems");
        var prefabAdd = boundary.NestedTypes.Single(t => t.Name == "CreatePrefabItems");
        var actualTargets = new[] { itemAdd, create, prefabAdd }.SelectMany(t =>
        {
            var runtime = typeof(DreamItemBoundary).GetNestedType(t.Name, BindingFlags.NonPublic);
            return (IEnumerable<MethodBase>)runtime.GetMethod("TargetMethods", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        }).ToArray();
        var nativeAdds = typeof(Inventory).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Where(m => m.Name == "AddItem").ToArray();
        check(actualTargets.Distinct().Count() == nativeAdds.Length && nativeAdds.All(m => actualTargets.Contains(m)),
            "All installed public and private AddItem overloads have admission guards");
        var spawn = mod.MainModule.Types.Single(t => t.Name == "DreamSpawnScope");
        // AccessTools' installed Mono bootstrap cannot run in this .NET runner.
        // Inspect its actual iterator and native method metadata instead.
        var inventoryFactory = spawn.NestedTypes.Single(t => t.Name == "InventoryFactories");
        var skippedFactory = typeof(DreamSpawnScope).GetNestedType("InventoryFactories", BindingFlags.NonPublic)
            .GetMethod("Finalizer", BindingFlags.NonPublic | BindingFlags.Static);
        previous = DreamSpawnScope.Begin(first);
        skippedFactory.Invoke(null, new object[] { null, null });
        check(DreamSpawnScope.Current.Id == Run, "A cancelled factory with no prefix state cannot clear its caller's owned scope");
        DreamSpawnScope.End(previous);
        var factoryNames = inventoryFactory.NestedTypes.Single(t => t.Name.StartsWith("<TargetMethods>", StringComparison.Ordinal))
            .Methods.Single(m => m.Name == "MoveNext").Body.Instructions.Select(i => i.Operand).OfType<string>().ToArray();
        check(factoryNames.Length == 4 && !factoryNames.Contains("DropItem")
            && factoryNames.All(name => typeof(Humanoid).GetMethods().Concat(typeof(Player).GetMethods()).Any(m => m.Name == name))
            && boundary.NestedTypes.Single(t => t.Name == "Drop").Methods.Any(m => m.Name == "Finalizer"),
            "Humanoid.DropItem keeps its scope inside the existing Boundary patch, preserving Quick Throw's verified drop-policy contract");
        check(Calls(spawn.NestedTypes.Single(t => t.Name == "ItemDropFactory").Methods.Single(m => m.Name == "Prefix")).Any(m => m.Name == "ItemSource")
            && Calls(spawn.NestedTypes.Single(t => t.Name == "ItemSaved").Methods.Single(m => m.Name == "Postfix")).Any(m => m.Name == "ItemSource"),
            "Generic native drop creation and saves share evidence-backed source selection for server-side splits");
        check(Calls(spawn.NestedTypes.Single(t => t.Name == "ItemRead").Methods.Single(m => m.Name == "Postfix")).Any(m => m.Name == "FromData")
            && Calls(spawn.NestedTypes.Single(t => t.Name == "ItemRead").Methods.Single(m => m.Name == "Postfix")).Any(m => m.Name == "ObserveWorldRead"),
            "Native network decoding restores verified provenance for telekinesis/Recall without needing an ItemDrop instance");
        var containerRead = boundary.NestedTypes.Single(t => t.Name == "ReadInventory");
        var loadTargets = ((IEnumerable<MethodBase>)typeof(DreamItemBoundary).GetNestedType("ReadInventory", BindingFlags.NonPublic)
            .GetMethod("TargetMethods", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null)).ToArray();
        var nativeLoads = typeof(Inventory).GetMethods().Where(m => m.Name == nameof(Inventory.Load)).ToArray();
        check(nativeLoads.Length == 2 && loadTargets.Length == nativeLoads.Length && loadTargets.All(m => m != null)
            && nativeLoads.All(m => loadTargets.Contains(m)),
            "Both independent native Inventory.Load overloads resolve explicitly and receive the read guard");
        var readPatch = typeof(DreamItemBoundary).GetNestedType("ReadInventory", BindingFlags.NonPublic);
        var readPrefix = readPatch.GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
        var readFinalizer = readPatch.GetMethod("Finalizer", BindingFlags.NonPublic | BindingFlags.Static);
        var addPrefix = typeof(DreamItemBoundary).GetNestedType("Add", BindingFlags.NonPublic)
            .GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
        var addFinalizer = typeof(DreamItemBoundary).GetNestedType("Add", BindingFlags.NonPublic)
            .GetMethod("Finalizer", BindingFlags.NonPublic | BindingFlags.Static);
        var readingField = typeof(DreamItemBoundary).GetField("reading", BindingFlags.NonPublic | BindingFlags.Static);
        var candidate = new Inventory("Detached checkpoint candidate", null, 8, 4);
        DreamItemBoundary.Bind(candidate, "");
        foreach (var target in loadTargets)
        {
            var taggedCandidate = Item(); taggedCandidate.m_customData[DreamItemBoundary.ItemTag] = Run;
            var readArgs = new object[] { candidate, new ZPackage(), null };
            check((bool)readPrefix.Invoke(null, readArgs), "Native read scope opens for a detached candidate: " + target);
            try
            {
                var addArgs = new object[] { candidate, new object[] { 1, taggedCandidate, true }, null };
                try
                {
                    check((bool)addPrefix.Invoke(null, addArgs) && !DreamItemBoundary.Admit(Run, taggedCandidate)
                        && !DreamItemBoundary.Admit(null, taggedCandidate),
                        "Tagged ItemData can be decoded without becoming a trusted transfer or being dropped by the AddItem guard");
                }
                finally { addFinalizer.Invoke(null, new object[] { addArgs[2], null }); }
            }
            finally { readFinalizer.Invoke(null, new object[] { candidate, readArgs[2], null }); }
            check(readingField.GetValue(null) == null && taggedCandidate.m_customData[DreamItemBoundary.ItemTag] == Run,
                "Completing a detached native read restores its scope without changing serialized provenance");
            candidate.GetAllItems().Clear(); candidate.GetAllItems().Add(taggedCandidate);
            DreamItemProvenance.AcceptSnapshot(candidate, Run);
            check(DreamItemBoundary.Admit(Run, taggedCandidate), "Only subsequent accepted-checkpoint validation authorizes the decoded candidate");
        }
        IEnumerable<TypeDefinition> Types(TypeDefinition type) => new[] { type }.Concat(type.NestedTypes.SelectMany(Types));
        var nativeTypes = game.MainModule.Types.SelectMany(Types).ToDictionary(t => t.FullName);
        foreach (var patch in new[] { boundary, spawn, mod.MainModule.Types.Single(t => t.Name == "DreamWorldItemStacking") }
            .SelectMany(Types).SelectMany(t => t.CustomAttributes)
            .Where(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch" && a.ConstructorArguments.Count >= 2))
        {
            var declaring = (TypeReference)patch.ConstructorArguments[0].Value;
            var name = (string)patch.ConstructorArguments[1].Value;
            var candidates = nativeTypes[declaring.FullName].Methods.Where(m => m.Name == name);
            if (patch.ConstructorArguments.Count == 3)
            {
                var arguments = ((CustomAttributeArgument[])patch.ConstructorArguments[2].Value)
                    .Select(a => ((TypeReference)a.Value).FullName).ToArray();
                candidates = candidates.Where(m => m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(arguments));
            }
            check(candidates.Count() == 1, "Declarative boundary patch resolves an unambiguous installed native target: " + declaring.FullName + "." + name);
        }
        check(Calls(containerRead.Methods.Single(m => m.Name == "Finalizer")).Any(m => m.Name == "BindContainer")
            && Calls(containerRead.Methods.Single(m => m.Name == "Finalizer")).Any(m => m.Name == "AddRange")
            && boundary.NestedTypes.Any(t => t.Name == "ReadContainer"),
            "Confirmed native container reloads re-establish evidence and restore the previous items on rejected or missing-prefab reads");
        check(Calls(spawn.NestedTypes.Single(t => t.Name == "ItemSaved").Methods.Single(m => m.Name == "Postfix")).Any(m => m.Name == "KnownRun"),
            "Saving ItemData cannot stamp a world object on a claimed string tag alone");
        check(Calls(spawn.NestedTypes.Single(t => t.Name == "ItemCreated").Methods.Single(m => m.Name == "Postfix")).Any(m => m.Name == "EstablishWorld")
            && Calls(spawn.Methods.Single(m => m.Name == "Tag")).Any(m => m.Name == "CanStamp"),
            "World creation records provenance and rejects conflicting full world stamps");
        check(!mod.MainModule.Types.Single(t => t.Name == "DreamItemProvenance").Methods.Where(m => m.HasBody).SelectMany(Calls)
            .Any(m => m.DeclaringType.Name == "DreamLootCatalog" || m.DeclaringType.Name == "DreamUpgradeRules"),
            "General item admission has no dependency on loot assortment, technology level or upgrade price");
    }
}
