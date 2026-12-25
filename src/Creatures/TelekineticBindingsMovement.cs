using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Creatures
{
    // ModifySpeed also participates in rotation, while ModifyWalkVelocity scales the final
    // Rigidbody velocity (including dodge root motion/pushback). Neither is a safe general
    // status-effect hook for this debuff. Replace ONLY the first speed-mod call in walking:
    // vanilla walking/jogging/sprint/crouch speed, before untouched ApplyRootMotion/pushback.
    [HarmonyPatch(typeof(Character), "UpdateWalking")]
    internal static class TelekineticBindingsMovement
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            var original = AccessTools.Method(typeof(SEMan), nameof(SEMan.ApplyStatusEffectSpeedMods));
            var replacement = AccessTools.Method(typeof(TelekineticBindingsMovement), nameof(WalkingSpeed));
            var count = 0;
            foreach (var instruction in list) if (instruction.Calls(original)) count++;
            // Fail visibly on a changed game layout instead of accidentally slowing rotation/dodge.
            if (count != 2) throw new InvalidOperationException("TelekineticBindings: expected two native walking/turn-speed calls; inspect Character.UpdateWalking.");
            foreach (var instruction in list)
                if (instruction.Calls(original)) { instruction.opcode = OpCodes.Call; instruction.operand = replacement; break; }
            return list;
        }
        private static void WalkingSpeed(SEMan seman, ref float speed, Vector3 direction)
        {
            seman.ApplyStatusEffectSpeedMods(ref speed, direction);
            speed *= TelekineticBindings.WalkingFactor(seman);
        }
    }
}
