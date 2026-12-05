using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Input
{
    // Rewrite only the relevant vanilla reads, independent of getter inlining and Update order.
    [HarmonyPatch]
    internal static class GamepadAbilityInput
    {
        private const string North = "JoyButtonY", West = "JoyButtonX", South = "JoyButtonA";
        internal const string Block = "JoyBlock";

        // ButtonDef.Held can fall back to stale press flags from one update phase.
        // The bound action's level is shared by vanilla FixedUpdate and our Update.
        internal static bool IsHeld(ZInput input, string name) => input.GetButtonDef(name)?.ButtonAction?.IsPressed() == true;

        internal static GamepadAbilityButton ReadHeld(ZInput input) =>
            (IsHeld(input, North) ? GamepadAbilityButton.Switch : GamepadAbilityButton.None)
            | (IsHeld(input, West) ? GamepadAbilityButton.Use : GamepadAbilityButton.None)
            | (IsHeld(input, South) ? GamepadAbilityButton.Alternate : GamepadAbilityButton.None);

        private static bool IsFaceAction(string name)
        {
            switch (name)
            {
                case North: case "JoySit": case "JoyUse": case "JoyJump": case "JoyDodge":
                    return true;
                default:
                    return false;
            }
        }

        internal static GamepadAbilityButton FaceButtonForAction(string name, string path)
        {
            if (name == North) return GamepadAbilityButton.Switch;
            if (!IsFaceAction(name)) return GamepadAbilityButton.None;
            switch (path)
            {
                case "<Gamepad>/buttonNorth": return GamepadAbilityButton.Switch;
                case "<Gamepad>/buttonWest": return GamepadAbilityButton.Use;
                case "<Gamepad>/buttonSouth": return GamepadAbilityButton.Alternate;
                default: return GamepadAbilityButton.None;
            }
        }

        internal static IEnumerable<MethodBase> TargetMethods()
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (var (type, name) in new[]
            {
                (typeof(InventoryGui), "Update"), (typeof(PlayerController), "FixedUpdate"), (typeof(Player), "HandleRadialInput")
            })
            {
                var method = type.GetMethod(name, instance, null, Type.EmptyTypes, null);
                if (method != null) yield return method;
                else InputHooks.Warn($"Utility Sorcery: gamepad filter skipped for {type.Name}.{name}: method not found.");
            }
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var radial = original.DeclaringType == typeof(Player);
            var expected = radial ? new[] { "JoySit" } : original.DeclaringType == typeof(InventoryGui)
                ? new[] { North, North } : new[] { "JoyJump", "JoyDodge" };
            var native = (radial ? (Func<string, bool>)ZInput.GetButtonUp : ZInput.GetButtonDown).Method;
            var wrapper = (radial ? (Func<string, bool>)ReadUp : ReadDown).Method;
            var list = instructions.ToList();
            var sites = new List<int>(expected.Length);
            for (var i = 1; i < list.Count; i++)
                if (list[i - 1].opcode == OpCodes.Ldstr && list[i - 1].operand is string name && expected.Contains(name)
                    && list[i].opcode == OpCodes.Call && Equals(list[i].operand, native))
                    sites.Add(i);

            // Leave vanilla intact if a game update or another transpiler changes the expected reads.
            if (!sites.Select(i => (string)list[i - 1].operand).SequenceEqual(expected))
            {
                InputHooks.Warn($"Utility Sorcery: gamepad filter skipped for {original.DeclaringType.Name}.{original.Name}: unexpected button reads.");
                return list;
            }
            foreach (var i in sites) list[i].operand = wrapper;
            return list;
        }

        private static bool ReadDown(string name) => ZInput.GetButtonDown(name) && !SuppressesNative(name);
        private static bool ReadUp(string name) => ZInput.GetButtonUp(name) && !SuppressesNative(name);

        internal static bool SuppressesNative(string name)
        {
            if (!IsFaceAction(name)) return false;
            var captured = SorceryInput.SampleGamepad();
            return captured != GamepadAbilityButton.None && (captured & FaceButtonForAction(name,
                name == North ? null : ZInput.instance?.GetButtonDef(name)?.GetActionPath(true))) != 0;
        }
    }
}
