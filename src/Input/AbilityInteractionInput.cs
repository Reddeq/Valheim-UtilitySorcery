using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Input
{
    // Player.Interact is not called when aiming at empty space. There is no public
    // input-consumption hook. Replace only the four Use/JoyUse reads in Player.Update,
    // at their original position after vanilla's input gate, so script Update order is irrelevant.
    [HarmonyPatch(typeof(Player), "Update")]
    internal static class AbilityInteractionInput
    {
        internal const string Use = "Use", JoyUse = "JoyUse";
        private static readonly InteractionPressLatch press = new InteractionPressLatch();
        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            // Exact typed delegates resolve the same native overload without
            // initializing Harmony's runtime reflection helpers in FrameworkChecks.
            var down = ((Func<string, bool>)ZInput.GetButtonDown).Method;
            var held = ((Func<string, bool>)ZInput.GetButton).Method;
            var readDown = ((Func<string, bool>)ReadDown).Method;
            var readHeld = ((Func<string, bool>)ReadHeld).Method;
            var list = new List<CodeInstruction>(instructions);
            var sites = new List<int>(4);
            for (var i = 1; i < list.Count; i++)
                if (list[i - 1].opcode == OpCodes.Ldstr && list[i - 1].operand is string name
                    && (name == Use || name == JoyUse) && list[i].opcode == OpCodes.Call
                    && (Equals(list[i].operand, down) || Equals(list[i].operand, held)))
                    sites.Add(i);

            // Validate each device separately. A foreign JoyUse rewrite must
            // not disable an otherwise intact keyboard Use pair (or vice versa).
            foreach (var name in new[] { Use, JoyUse })
            {
                var pair = sites.FindAll(i => Equals(list[i - 1].operand, name));
                if (pair.Count != 2 || !pair.Exists(i => Equals(list[i].operand, down))
                    || !pair.Exists(i => Equals(list[i].operand, held)))
                {
                    InputHooks.Warn("Utility Sorcery: interaction filter skipped for " + name
                        + " in Player.Update: expected one down and one held read, got " + pair.Count);
                    continue;
                }
                foreach (var i in pair)
                {
                    list[i].operand = Equals(list[i].operand, down) ? readDown : readHeld;
                    list[i].opcode = OpCodes.Call;
                }
            }
            return list;
        }

        // The keyboard action is also sampled by our own Update. The shared
        // press latch makes either execution order safe and catches presses
        // when vanilla skips its interaction block (e.g. no hover target).
        internal static void PollKeyboard()
        {
            if (ZInput.instance == null) return;
            Read(Use, true, heldSessionOnly: true);
        }

        private static bool ReadDown(string name) => Read(name, true);
        private static bool ReadHeld(string name) => Read(name, false);
        private static bool Read(string name, bool down, bool heldSessionOnly = false)
        {
            if (Progression.OdinRitual.BlocksInput) return false;
            var value = ReadNative(name, down);
            var captures = heldSessionOnly ? SorceryInput.CapturesHeldInteraction : SorceryInput.CapturesInteraction;
            var consume = press.Consume(SorceryInput.AllowsAbilityInput, captures,
                down, value, ReadNative(Use, false) || ReadNative(JoyUse, false), Time.frameCount, out var invoke);
            if (invoke) SorceryInput.UseInteraction();
            return value && !consume;
        }

        private static bool ReadNative(string name, bool down) => (down ? ZInput.GetButtonDown(name) : ZInput.GetButton(name))
            && !GamepadAbilityInput.SuppressesNative(name);
    }
}
