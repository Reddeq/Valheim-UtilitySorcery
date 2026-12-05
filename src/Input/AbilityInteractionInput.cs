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
            var down = AccessTools.Method(typeof(ZInput), nameof(ZInput.GetButtonDown));
            var held = AccessTools.Method(typeof(ZInput), nameof(ZInput.GetButton));
            var list = new List<CodeInstruction>(instructions);
            var sites = new List<int>(4);
            for (var i = 1; i < list.Count; i++)
                if (list[i - 1].opcode == OpCodes.Ldstr && list[i - 1].operand is string name
                    && (name == Use || name == JoyUse) && (list[i].Calls(down) || list[i].Calls(held)))
                    sites.Add(i);

            // Validate before touching any instruction: another transpiler may have
            // replaced some reads. Keep its IL intact rather than aborting Harmony.
            if (sites.Count != 4)
            {
                InputHooks.Warn("Utility Sorcery: interaction filter skipped for Player.Update: expected four Use/JoyUse reads, got " + sites.Count);
                return list;
            }
            foreach (var i in sites)
            {
                list[i].operand = AccessTools.Method(typeof(AbilityInteractionInput),
                    list[i].Calls(down) ? nameof(ReadDown) : nameof(ReadHeld));
                list[i].opcode = OpCodes.Call;
            }
            return list;
        }

        private static bool ReadDown(string name) => Read(name, true);
        private static bool ReadHeld(string name) => Read(name, false);
        private static bool Read(string name, bool down)
        {
            if (Progression.OdinRitual.BlocksInput) return false;
            var value = ReadNative(name, down);
            var consume = press.Consume(SorceryInput.AllowsGameplayInput, SorceryInput.CapturesInteraction,
                down, value, ReadNative(Use, false) || ReadNative(JoyUse, false), Time.frameCount, out var invoke);
            if (invoke) SorceryInput.UseInteraction();
            return value && !consume;
        }

        private static bool ReadNative(string name, bool down) => (down ? ZInput.GetButtonDown(name) : ZInput.GetButton(name))
            && !GamepadAbilityInput.SuppressesNative(name);
    }
}
