using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamPickupFeedbackChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const string request = "1234567890abcdef1234567890abcdef";
        DreamRun Run(bool taken) => new DreamRun
        {
            id = "abcdef1234567890abcdef1234567890", floor = 1, revision = 2,
            content = new DreamFloorContent
            {
                finds = { new DreamFind { id = "find", prefab = "Coins", amount = 17, taken = taken } }
            }
        };
        var before = Run(false); var after = Run(true);
        after.content.operations.Add(request);
        DreamFind Receipt(string op = "loot", string target = "find", string id = request)
            => DreamPickupFeedback.ConfirmedFind(before, after, id, op, target);
        check(Receipt() == after.content.finds[0] && Receipt().amount == 17,
            "Confirmed loot retains the exact awarded coin count");
        foreach (var award in new[] { ("Club", 1), ("CookedMeat", 3), ("Coins", 42) })
        {
            before.content.finds[0].prefab = after.content.finds[0].prefab = award.Item1;
            before.content.finds[0].amount = after.content.finds[0].amount = award.Item2;
            check(Receipt()?.amount == award.Item2 && Receipt()?.prefab == award.Item1,
                "Pickup receipt identifies the awarded item and amount: " + award.Item1);
        }
        check(Receipt("buy") == null && Receipt("upgrade") == null && Receipt("hello") == null
            && Receipt(target: null) == null && Receipt(target: "missing") == null,
            "Only the pending loot target can produce pickup feedback, never reconnect or other operations");
        check(Receipt(id: "different") == null && Receipt(id: null) == null,
            "Unconfirmed and malformed transaction IDs produce no feedback");
        after.content.operations.Clear();
        check(Receipt() == null, "Denied transactions, including full inventory, have no confirmed loot receipt");
        after.content.operations.Add(request);
        before.content.operations.Add(request);
        check(Receipt() == null, "An already applied transaction ID cannot produce a second receipt");
        before.content.operations.Clear();
        before.content.finds[0].taken = true;
        check(Receipt() == null, "Previously collected finds produce no feedback on replay or reconnect");
        before.content.finds[0].taken = false; after.content.finds[0].taken = false;
        check(Receipt() == null, "An unchanged find cannot produce a success notification");
        after.content.finds[0].taken = true; after.floor++;
        check(Receipt() == null, "A receipt from another floor cannot produce feedback");
        after.floor--; after.revision++;
        check(Receipt() == null, "A receipt from another revision cannot produce feedback");
        after.revision--; after.id = "another";
        check(Receipt() == null, "A receipt from another dream cannot produce feedback");

        var fragmentBefore = Run(false); var fragmentAfter = Run(false);
        fragmentAfter.content.operations.Add(request);
        fragmentAfter.content.fragmentDrops = new System.Collections.Generic.List<DreamFind> {
            new DreamFind { id = "drop-enemy-1", prefab = DreamFragments.Prefab, amount = 10, taken = true } };
        check(DreamPickupFeedback.ConfirmedFind(fragmentBefore, fragmentAfter, request, "loot", "drop-enemy-1")?.amount == 10,
            "A newly replicated death drop produces feedback from its confirmed server receipt");
        fragmentBefore.content.operations.Add(request);
        check(DreamPickupFeedback.ConfirmedFind(fragmentBefore, fragmentAfter, request, "loot", "drop-enemy-1") == null,
            "Repeated death-drop receipts cannot replay pickup feedback");

        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamPickupFeedback).Assembly.Location);
        var manager = mod.MainModule.Types.Single(t => t.Name == "DreamRunManager");
        var receive = manager.Methods.Single(m => m.Name == "Receive").Body.Instructions.ToList();
        int Call(string type, string method) => receive.FindIndex(i => i.Operand is MethodReference m
            && m.DeclaringType.Name == type && m.Name == method);
        int install = Call("DreamCharacterContext", "InstallEconomyInventory");
        int show = Call("DreamPickupFeedback", "Show");
        check(install > 0 && show > install
            && receive.Skip(install + 1).Take(show - install - 1).Any(i => i.Operand is MethodReference m
                && m.DeclaringType.Name == "DreamPersistence" && m.Name == "Store"),
            "Feedback runs only after inventory installation and persistence both return successfully");
        int clear = Call("DreamRunManager", "ClearRequest");
        int pending = receive.FindIndex(i => i.Operand is FieldReference f && f.Name == "pending");
        check(pending >= 0 && pending < clear && clear < install
            && receive.Skip(pending).Take(clear - pending).Any(i => i.Operand is MethodReference m && m.Name == "op_Inequality"),
            "The existing pending transaction ID gate consumes the receipt before installation and presentation");
        var feedback = mod.MainModule.Types.Single(t => t.Name == "DreamPickupFeedback");
        var presentation = feedback.Methods.Single(m => m.Name == "Show");
        var calls = presentation.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(calls.Any(m => m.Name == "IsLocalOwner") && calls.Any(m => m.Name == "IsDedicated")
            && calls.Any(m => m.DeclaringType.Name == "Character" && m.Name == "ShowPickupMessage")
            && calls.Any(m => m.DeclaringType.Name == "ZNetScene" && m.Name == "GetPrefab")
            && calls.Any(m => m.Name == "Instantiate")
            && !calls.Any(m => m.Name == "InvokeRPC" || m.Name == "InvokeRoutedRPC" || m.Name == "AddItem"),
            "Presentation uses vanilla pickup UI and effects only for the local player, without RPCs or another item grant");
        check(presentation.Body.Instructions.Any(i => Equals(i.Operand, "sfx_pickable_pick"))
            && !presentation.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_pickupEffects")
            && calls.Any(m => m.DeclaringType.Name == "AudioSource" && m.Name == "set_spatialBlend"),
            "Loot plays the native stone collection SFX locally without camera-distance attenuation");
        check(presentation.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally
            && presentation.Body.Instructions.Where(i => i.Offset >= h.HandlerStart.Offset && i.Offset < h.HandlerEnd.Offset)
                .Any(i => i.OpCode == OpCodes.Stsfld && i.Operand is FieldReference f && f.Name == "m_forceDisableInit")),
            "Local effect creation restores the network initialization setting in finally");
        check(!manager.Methods.Single(m => m.Name == "UseContent").Body.Instructions
            .Select(i => i.Operand).OfType<MethodReference>().Any(m => m.DeclaringType.Name == "DreamPickupFeedback"),
            "Pressing interact does not play pickup feedback before the server reply");

        using var game = AssemblyDefinition.ReadAssembly(typeof(Player).Assembly.Location);
        var nativePickup = game.MainModule.Types.Single(t => t.Name == "Humanoid").Methods.Single(m => m.Name == "Pickup");
        check(nativePickup.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_pickupEffects")
            && nativePickup.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "ShowPickupMessage"),
            "Installed Valheim uses the same effects and notification for ordinary item pickup");
        var nativeMessage = game.MainModule.Types.Single(t => t.Name == "Character").Methods.Single(m => m.Name == "ShowPickupMessage");
        check(nativeMessage.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_name")
            && nativeMessage.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "GetIcon")
            && nativeMessage.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldarg_2)
            && nativeMessage.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldc_I4_1),
            "Native pickup message forwards the item name, icon and award count to the TopLeft HUD");
        var hud = game.MainModule.Types.Single(t => t.Name == "MessageHud");
        check(hud.Methods.Single(m => m.Name == "ShowMessage").Body.Instructions
                .Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "Localization" && m.Name == "Localize")
            && hud.Methods.Single(m => m.Name == "UpdateMessage").Body.Instructions.Any(i => Equals(i.Operand, " x")),
            "Native HUD localizes pickup names and formats multiple items with its usual count suffix");
        var awake = game.MainModule.Types.Single(t => t.Name == "ZNetView").Methods.Single(m => m.Name == "Awake").Body.Instructions;
        check(awake[0].Operand is FieldReference flag && flag.Name == "m_forceDisableInit"
            && awake.Take(10).Any(i => i.Operand is MethodReference m && m.Name == "Destroy")
            && awake.Take(10).Any(i => i.OpCode == OpCodes.Ret),
            "Installed ZNetView supports disabling initialization before network objects can be created");
    }
}
