using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Input;
using static ReddeqsUtilitySorcery.Input.GamepadAbilityButton;

internal static class GamepadAbilityChecks
{
    private const GamepadAbilityButton Next = GamepadAbilityButton.Switch;

    public static void Run(Action<bool, string> check)
    {
        var gesture = new GamepadAbilityGesture();
        void Sample(GamepadAbilityButton buttons, bool block = true, string ability = AbilityIds.Shift, bool enabled = true)
            => gesture.Sample(buttons, block, enabled, ability);

        Sample(Next, block: false);
        Sample(Next);
        check(gesture.TakeCommands() == None && gesture.Captured == None,
            "Gamepad: pressing block after Triangle does not steal inventory");
        Sample(None);
        Sample(Next | Use);
        check(gesture.TakeCommands() == Next && gesture.Captured == (Next | Use) && !gesture.UseHeld,
            "Gamepad: Triangle takes priority over simultaneous Square");
        Sample(Next | Use);
        check(gesture.TakeCommands() == None, "Gamepad: repeated native reads never duplicate a command");
        Sample(None);
        check(gesture.Captured == (Next | Use), "Gamepad: capture covers vanilla reads of the same release");
        Sample(Next, block: false);
        check((gesture.Captured & Next) == None, "Gamepad: a new unmodified press belongs to vanilla");
        Sample(None);

        Sample(Use);
        check(gesture.TakeCommands() == Use && gesture.UseHeld && gesture.AlternateAvailable, "Gamepad: Square starts the primary gesture and exposes the alternate");
        Sample(Use | Alternate);
        check(gesture.TakeCommands() == Alternate && !gesture.UseHeld && (gesture.Captured & Alternate) != None,
            "Gamepad: Cross replaces the pending primary with the alternative");
        Sample(Use);
        Sample(Use | Alternate);
        check(gesture.TakeCommands() == None, "Gamepad: a second Cross cannot cast twice for one Square hold");
        Sample(None);

        Sample(Use | Alternate, ability: AbilityIds.Telekinesis);
        check(gesture.TakeCommands() == Alternate, "Gamepad: simultaneous Square and Cross chooses Pull for Telekinesis");
        Sample(None, ability: AbilityIds.Telekinesis);
        Sample(Alternate);
        Sample(Use | Alternate);
        check(gesture.TakeCommands() == Use && (gesture.Captured & Alternate) == None,
            "Gamepad: Cross first stays a vanilla action");
        gesture.CommitHold();
        check(!gesture.AlternateAvailable, "Gamepad: committed hold hides the alternate hint");
        Sample(Use);
        Sample(Use | Alternate);
        check(gesture.TakeCommands() == None && gesture.UseHeld && gesture.Captured == Use,
            "Gamepad: once a hold commits, Cross no longer changes the ability");
        Sample(None);
        check(!gesture.UseHeld && gesture.ModifierHeld && gesture.TakeCommands() == None,
            "Gamepad: releasing Square with block held completes a pending tap or aim");

        Sample(Use);
        gesture.TakeCommands();
        Sample(None, block: false);
        check(!gesture.ModifierHeld && !gesture.UseHeld,
            "Gamepad: releasing block and Square together cancels instead of committing");
        Sample(Use);
        gesture.TakeCommands();
        Sample(Use, enabled: false);
        Sample(Use);
        check(gesture.TakeCommands() == None && !gesture.UseHeld && gesture.Captured == Use,
            "Gamepad: closing a menu with Square held cannot restart a cancelled gesture");
        Sample(None);
        Sample(Use);
        Sample(Use | Alternate, ability: AbilityIds.Clairvoyance);
        check(gesture.TakeCommands() == None && !gesture.UseHeld && (gesture.Captured & Alternate) == None,
            "Gamepad: a selection change discards queued use and does not steal Cross");
        Sample(None, ability: AbilityIds.Clairvoyance);
        Sample(Use | Alternate, ability: AbilityIds.Clairvoyance);
        check(gesture.TakeCommands() == Use && (gesture.Captured & Alternate) == None,
            "Gamepad: abilities without an alternative use Square without capturing Cross");
        VerifyCharacterInputGate(check);
        Wiring(check);
    }

    private static void VerifyCharacterInputGate(Action<bool, string> check)
    {
        bool Permits(bool[] state) => AbilityInputState.PermitsCast(state[0], state[1], state[2], state[3], state[4], state[5], state[6], state[7]);
        var clear = new bool[8];
        check(Permits(clear), "Ability input: free character state allows a deliberate cast");
        var names = new[] { "death", "teleport", "cutscene", "attachment", "sitting", "stagger", "attack", "dodge" };
        for (var i = 0; i < names.Length; i++)
        {
            var blocked = new bool[8]; blocked[i] = true;
            check(!Permits(blocked), "Ability input: " + names[i] + " blocks deliberate casts");
        }
        check(AbilityInputState.PermitsInteraction(false, false, false, false, false, false),
            "World interaction: private encounter has an independent character-state gate");
        for (var i = 0; i < 6; i++)
        {
            var blocked = new bool[6]; blocked[i] = true;
            check(!AbilityInputState.PermitsInteraction(blocked[0], blocked[1], blocked[2], blocked[3], blocked[4], blocked[5]),
                "World interaction: " + names[i] + " blocks private encounter interaction");
        }
        var hold = new AbilityHoldGesture();
        hold.Press(0, .5f);
        hold.Reset(); // interruption discards pending tap/hold
        check(hold.Tick(false, true, 1) == AbilityGestureAction.None, "Ability input: interrupted hold never casts on release");
        var pad = new GamepadAbilityGesture();
        pad.Sample(Use, true, true, AbilityIds.Telekinesis);
        pad.Sample(Use, true, false, null);
        check(pad.TakeCommands() == None, "Ability input: blocked gamepad drops pending commands");
        pad.Sample(Use, true, true, AbilityIds.Telekinesis);
        check(pad.TakeCommands() == None, "Ability input: held gamepad key does not cast after recovery");
        pad.Sample(None, true, true, AbilityIds.Telekinesis);
        pad.Sample(Use, true, true, AbilityIds.Telekinesis);
        check(pad.TakeCommands() == Use, "Ability input: fresh gamepad press works after recovery");
        using var mod = AssemblyDefinition.ReadAssembly(typeof(SorceryInput).Assembly.Location);
        bool Calls(Type type, string method, string target) => mod.MainModule.GetType(type.FullName)
            .Methods.Single(m => m.Name == method).Body.Instructions.Any(i => i.Operand is MethodReference call && call.Name == target);
        check(Calls(typeof(SorceryInput), "get_AllowsAbilityInput", "CanCast")
            && Calls(typeof(SorceryInput), "Update", "get_AllowsAbilityInput")
            && Calls(typeof(SorceryInput), "Update", "CancelPendingInput")
            && Calls(typeof(SorceryInput), "CancelPendingInput", "InterruptInput")
            && Calls(typeof(AbilityController), "ValidatePlayer", "CanCast")
            && Calls(typeof(AbilityController), "FixedUpdate", "get_AllowsAbilityInput")
            && Calls(typeof(AbilityController), "InterruptInput", "EndSession"),
            "Ability input: live dispatch, controller validation and sustained ticks use the common gate");
    }

    private static void Wiring(Action<bool, string> check)
    {
        var inputType = typeof(SorceryInput).Assembly.GetType("ReddeqsUtilitySorcery.Input.GamepadAbilityInput");
        check(inputType != null, "Gamepad: native action filter exists in the compiled mod");
        var filter = inputType.GetMethod("FaceButtonForAction", BindingFlags.NonPublic | BindingFlags.Static);
        var faceButton = (Func<string, string, GamepadAbilityButton>)filter.CreateDelegate(typeof(Func<string, string, GamepadAbilityButton>));
        const string north = "<Gamepad>/buttonNorth", west = "<Gamepad>/buttonWest", south = "<Gamepad>/buttonSouth";
        check(faceButton("JoyButtonY", null) == Next && faceButton("Inventory", north) == None,
            "Gamepad: the physical inventory shortcut is captured directly, never its keyboard action");
        check(faceButton("JoyUse", south) == Alternate && faceButton("JoyUse", west) == Use
            && faceButton("JoySit", west) == Use && faceButton("JoyJump", south) == Alternate,
            "Gamepad: the same physical face button takes precedence in Classic and Alternate layouts");
        check(faceButton("JoyJump", "<Gamepad>/buttonEast") == None && faceButton("JoyDodge", "<Gamepad>/buttonEast") == None
            && faceButton("JoyBlock", west) == None && faceButton("Use", west) == None,
            "Gamepad: different face buttons, keyboard and the vanilla block are not swallowed");

        using var mod = AssemblyDefinition.ReadAssembly(typeof(SorceryInput).Assembly.Location);
        var input = mod.MainModule.GetType(typeof(SorceryInput).FullName);
        var hook = mod.MainModule.GetType(inputType.FullName);
        var nativeTargets = (System.Collections.Generic.IEnumerable<MethodBase>)inputType
            .GetMethod("TargetMethods", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        var targets = nativeTargets.ToArray();
        check(hook.CustomAttributes.Any(x => x.AttributeType.Name == "HarmonyPatch")
            && targets.Select(m => (m.DeclaringType, m.Name)).SequenceEqual(new[]
            {
                (typeof(InventoryGui), "Update"), (typeof(PlayerController), "FixedUpdate"), (typeof(Player), "HandleRadialInput")
            }), "Gamepad: intercept vanilla inventory and movement at their consumers, not inside global ZInput getters");
        VerifyNativeReads(check, inputType, targets[0], "GetButtonDown", "ReadDown", "JoyButtonY", "JoyButtonY");
        VerifyNativeReads(check, inputType, targets[1], "GetButtonDown", "ReadDown", "JoyJump", "JoyDodge");
        VerifyNativeReads(check, inputType, targets[2], "GetButtonUp", "ReadUp", "JoySit");
        check(targets.All(t => InputHooks.ShouldPatchGamepadTarget(t, false))
            && targets.Take(2).All(t => InputHooks.ShouldPatchGamepadTarget(t, true))
            && !InputHooks.ShouldPatchGamepadTarget(targets[2], true),
            "Gamepad: Zen.ModLib compatibility skips only the radial JoySit hook");
        check(InputHooks.IsOptionalPatchType(inputType) && InputHooks.IsOptionalPatchType(typeof(AbilityInteractionInput)),
            "Input: both fragile transpilers are isolated from the main patch discovery");
        VerifyForeignInputReads(check, inputType, targets[2]);
        bool Calls(TypeDefinition type, string method, string destination) => type.Methods.Single(m => m.Name == method)
            .Body.Instructions.Any(i => i.Operand is MethodReference call && call.Name == destination);
        check(Calls(hook, "IsHeld", "IsPressed") && !Calls(hook, "IsHeld", "get_Held"),
            "Gamepad: both update phases sample the same physical hold, not phase-local ZInput edges");
        check(Calls(hook, "ReadDown", "SuppressesNative") && Calls(hook, "ReadUp", "SuppressesNative"),
            "Gamepad: patched vanilla reads return through the shared chord filter");
        var interaction = mod.MainModule.GetType(typeof(AbilityInteractionInput).FullName);
        check(Calls(interaction, "Read", "ReadNative") && Calls(interaction, "ReadNative", "SuppressesNative"),
            "Gamepad: captured interaction is filtered before the existing Telekinesis interaction latch");
        check(Calls(input, "Update", "PollKeyboard") && Calls(interaction, "PollKeyboard", "Read"),
            "Interaction: keyboard polling does not depend on vanilla reaching the interaction block");
        check(Calls(interaction, "Read", "get_CapturesInteraction")
            && Calls(interaction, "Read", "get_AllowsWorldInteraction")
            && Calls(input, "get_CapturesInteraction", "get_AllowsWorldInteraction")
            && Calls(input, "get_CapturesInteraction", "get_CapturesHeldInteraction")
            && Calls(input, "get_AllowsWorldInteraction", "CanInteract")
            && Calls(input, "UseInteraction", "TryInteract"),
            "Interaction: fallback routes private encounters through the shared latch and independent world gate");
        var latch = new InteractionPressLatch();
        check(latch.Consume(true, true, true, true, true, 10, out var first) && first
            && latch.Consume(true, false, true, true, true, 10, out var second) && !second
            && !latch.Consume(true, false, false, false, false, 11, out _)
            && latch.Consume(true, true, true, true, true, 12, out var fresh) && fresh,
            "Interaction: fallback and native reads cannot claim twice, even if the first claim removes its target");
        check(Calls(input, "Update", "TakeCommands") && Calls(input, "Update", "RouteGamepadAlternate")
            && Calls(input, "Update", "UseGamepadAbility") && Calls(input, "Update", "UseSelectedAbility"),
            "Gamepad: the real input loop dispatches the pad intents without replacing the keyboard path");
        check(Calls(input, "RouteGamepadAlternate", "TryCreatureForce") && Calls(input, "RouteGamepadAlternate", "UseGamepadAbility"),
            "Gamepad: alternative input uses existing creature-force and Shift cast paths");
        var controller = mod.MainModule.GetType(typeof(AbilityController).FullName);
        var shift = mod.MainModule.GetType("ReddeqsUtilitySorcery.Abilities.Shift.ShiftAbility");
        check(Calls(controller, "UseSelectedAbilityCore", "set_VerticalShiftRequested")
            && Calls(shift, "Validate", "get_VerticalShiftRequested"),
            "Gamepad: explicit directional intent flows through the normal Shift transaction");
    }

    private static void VerifyForeignInputReads(Action<bool, string> check, Type hook, MethodBase radial)
    {
        var ldstr = System.Reflection.Emit.OpCodes.Ldstr;
        var call = System.Reflection.Emit.OpCodes.Call;
        var gamepad = hook.GetMethod("Transpiler", BindingFlags.NonPublic | BindingFlags.Static);
        var interaction = typeof(AbilityInteractionInput).GetMethod("Transpiler", BindingFlags.NonPublic | BindingFlags.Static);
        var nativeDown = typeof(ZInput).GetMethod("GetButtonDown", new[] { typeof(string) });
        var nativeHeld = typeof(ZInput).GetMethod("GetButton", new[] { typeof(string) });
        var foreign = typeof(GamepadAbilityChecks).GetMethod(nameof(ForeignRead), BindingFlags.NonPublic | BindingFlags.Static);
        CodeInstruction[] Pair(string name, MethodInfo reader) => new[] { new CodeInstruction(ldstr, name), new CodeInstruction(call, reader) };
        var radialIl = Pair("JoySit", foreign);
        var radialResult = ((System.Collections.Generic.IEnumerable<CodeInstruction>)gamepad.Invoke(null, new object[] { radialIl, radial })).ToArray();
        check(radialResult.Length == 2 && Equals(radialResult[1].operand, foreign),
            "Gamepad: a previous JoySit rewrite is preserved without throwing");
        var vanilla = Pair("Use", nativeDown).Concat(Pair("JoyUse", nativeDown))
            .Concat(Pair("Use", nativeHeld)).Concat(Pair("JoyUse", nativeHeld)).ToArray();
        var output = ((System.Collections.Generic.IEnumerable<CodeInstruction>)interaction.Invoke(null, new object[] { vanilla })).ToArray();
        check(output.Where((x, i) => i % 2 == 1).All(x => x.operand is MethodInfo m && m.DeclaringType == typeof(AbilityInteractionInput)),
            "Interaction: all four native reads are filtered");
        foreach (var changed in new[]
        {
            Pair("Use", nativeDown).Concat(Pair("JoyUse", foreign)).Concat(Pair("Use", nativeHeld)).Concat(Pair("JoyUse", nativeHeld)).ToArray(),
            Pair("Use", nativeDown).Concat(Pair("JoyUse", nativeDown)).Concat(Pair("Use", nativeHeld)).Concat(Pair("JoyUse", nativeHeld)).Concat(Pair("Use", nativeDown)).ToArray()
        })
        {
            var before = changed.Select(x => x.operand).ToArray();
            var after = ((System.Collections.Generic.IEnumerable<CodeInstruction>)interaction.Invoke(null, new object[] { changed })).ToArray();
            var intact = before.Count(x => Equals(x, "Use")) == 2 ? "Use" : "JoyUse";
            check(after.Where((x, i) => i % 2 == 1 && Equals(before[i - 1], intact))
                .All(x => x.operand is MethodInfo m && m.DeclaringType == typeof(AbilityInteractionInput)),
                "Interaction: an intact device remains filtered independently");
            check(after.Where((x, i) => i % 2 == 1 && !Equals(before[i - 1], intact))
                .Select(x => x.operand).SequenceEqual(before.Where((x, i) => i % 2 == 1 && !Equals(before[i - 1], intact))),
                "Interaction: ambiguous or foreign device reads remain untouched");
        }
    }

    private static bool ForeignRead(string name) => false;

    private static void VerifyNativeReads(Action<bool, string> check, Type hook, MethodBase target,
        string getterName, string wrapperName, params string[] expected)
    {
        using var game = AssemblyDefinition.ReadAssembly(target.DeclaringType.Assembly.Location);
        var body = game.MainModule.GetType(target.DeclaringType.FullName).Methods.Single(m => m.Name == target.Name).Body;
        var realGetter = typeof(ZInput).GetMethod(getterName, new[] { typeof(string) });
        var il = body.Instructions.Select(i => i.OpCode.Code switch
        {
            Mono.Cecil.Cil.Code.Ldstr => new CodeInstruction(System.Reflection.Emit.OpCodes.Ldstr, i.Operand),
            Mono.Cecil.Cil.Code.Call when i.Operand is MethodReference call && call.DeclaringType.Name == nameof(ZInput)
                && call.Name == getterName => new CodeInstruction(System.Reflection.Emit.OpCodes.Call, realGetter),
            _ => new CodeInstruction(System.Reflection.Emit.OpCodes.Nop)
        }).ToArray();
        var originalOperands = il.Select(i => i.operand).ToArray();
        var transpiler = hook.GetMethod("Transpiler", BindingFlags.NonPublic | BindingFlags.Static);
        var patched = ((System.Collections.Generic.IEnumerable<CodeInstruction>)transpiler.Invoke(null, new object[] { il, target })).ToArray();
        var changed = Enumerable.Range(1, patched.Length - 1).Where(i => !Equals(patched[i].operand, originalOperands[i])).ToArray();
        check(patched.Length == il.Length && changed.Select(i => originalOperands[i - 1] as string).SequenceEqual(expected)
            && changed.All(i => Equals(originalOperands[i], realGetter)
                && patched[i].operand is MethodInfo wrapper && wrapper.DeclaringType == hook && wrapper.Name == wrapperName),
            $"Gamepad: only {string.Join("/", expected.Distinct())} reads are rewritten in native {target.DeclaringType.Name}.{target.Name}");
    }
}
