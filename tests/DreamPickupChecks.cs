using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamPickupChecks
{
    internal static void Run(Action<bool,string> check)
    {
        DreamPickupFeedbackChecks.Run(check);
        DreamMarkerEffectsChecks.Run(check);
        // Context construction invokes Unity and Mono-targeted Harmony. Inspect
        // the shipped call order instead of simulating a Player on the .NET runner.
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        var context = mod.MainModule.Types.Single(t => t.Name == "DreamCharacterContext");
        var boundary = mod.MainModule.Types.Single(t => t.Name == "DreamItemBoundary");
        var manager = mod.MainModule.Types.Single(t => t.Name == "DreamRunManager");
        var enter = context.Methods.Single(m => m.Name == "Enter");
        var scope = boundary.Methods.Single(m => m.Name == "Run");
        check(enter.Parameters.Count == 3 && enter.Parameters[2].Name == "runId"
            && enter.Parameters[2].ParameterType.FullName == "System.String"
            && context.Fields.Single(f => f.Name == "RunId").IsInitOnly,
            "Entry carries an immutable explicit run identity for fresh and resumed dreams");
        check(scope.Body.Instructions.Select(i => i.Operand).OfType<FieldReference>()
            .Any(f => f.DeclaringType.Name == "DreamCharacterContext" && f.Name == "RunId")
            && !scope.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
                .Any(m => m.DeclaringType.Name == "DreamRunManager"),
            "Live inventory tagging works before the manager publishes the entering context");
        var entryCode = enter.Body.Instructions.ToList();
        int publish = entryCode.FindIndex(i => i.Operand is MethodReference m && m.Name == "set_Current");
        int admit = entryCode.FindIndex(i => i.Operand is MethodReference m && m.Name == "AcceptSnapshot");
        int install = entryCode.FindIndex(i => i.Operand is MethodReference m && m.Name == "set_DreamItemsInstalled");
        int tag = entryCode.FindIndex(i => i.Operand is MethodReference m && m.DeclaringType.Name == "DreamItemBoundary" && m.Name == "TagInventory");
        int changed = entryCode.FindIndex(i => i.Operand is FieldReference f && f.Name == "Changed");
        check(admit >= 0 && publish > admit && install > publish && tag > install && changed > tag,
            "Accepted snapshot is admitted before switching; installed items are validated before inventory notification");
        var receive = manager.Methods.Single(m => m.Name == "Receive").Body.Instructions;
        int call = receive.ToList().FindIndex(i => i.Operand is MethodReference m
            && m.DeclaringType.Name == "DreamCharacterContext" && m.Name == "Enter");
        check(call > 0 && receive[call-1].Operand is FieldReference id && id.Name == "id" && id.DeclaringType.Name == "DreamRun"
            && receive[call+1].Operand is FieldReference assigned && assigned.Name == "context",
            "Manager passes the accepted RunId into Enter before assigning its returned context");
        var decode = mod.MainModule.Types.Single(t => t.Name == "DreamContentTransactions").Methods.Single(m => m.Name == "Decode");
        var decodeCalls = decode.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(Array.FindIndex(decodeCalls,m => m.Name == "TryGetValue") >= 0
            && Array.FindIndex(decodeCalls,m => m.Name == "Bind") > Array.FindIndex(decodeCalls,m => m.Name == "TryGetValue")
            && decode.Body.Instructions.Any(i => i.Operand is string s && s == "Invalid or foreign dream transaction item."),
            "Server still rejects untagged or foreign items before binding the transaction inventory");

        const string run = "1234567890abcdef1234567890abcdef";
        var ordinary = new ItemDrop.ItemData { m_stack = 1, m_quality = 1, m_durability = 100 };
        ordinary.m_customData["third.party.property"] = "preserve";
        var dream = ordinary.Clone();
        dream.m_customData[DreamItemBoundary.ItemTag] = run;
        var package = new ZPackage(); dream.Save(package); package.SetPos(0);
        var restored = ItemDrop.ItemData.Load(package,(global::Version.Item)110).Item2;
        check(restored.m_customData[DreamItemBoundary.ItemTag] == run
            && restored.m_customData["third.party.property"] == "preserve",
            "Native ItemData serialization preserves the dream tag and other custom data");
        check(!ordinary.m_customData.ContainsKey(DreamItemBoundary.ItemTag)
            && !ReferenceEquals(ordinary.m_customData,dream.m_customData),
            "Tagging the temporary item copy leaves the ordinary item's metadata unchanged");
        check(DreamItemBoundary.Accepts(run,restored.m_customData[DreamItemBoundary.ItemTag])
            && !DreamItemBoundary.Accepts(null,run) && !DreamItemBoundary.Accepts("another-run",run),
            "Tagged items remain restricted to their own dream inventory");
    }
}
