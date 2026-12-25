using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Input
{
    // There is no camera zoom event/API. Replace only this method's wheel reads,
    // preserving camera tracking, collision, gamepad zoom and other consumers of ZInput.
    // Registered by the existing assembly-wide Harmony installation.
    [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
    internal static class AbilityCameraInput
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(ZInput), nameof(ZInput.GetMouseScrollWheel));
            var replacement = AccessTools.Method(typeof(AbilityCameraInput), nameof(ReadCameraScroll));
            var count = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(original))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                    count++;
                }
                yield return instruction;
            }
            if (count == 0) Jotunn.Logger.LogWarning("Telekinesis: camera wheel interception unavailable; inspect GameCamera.UpdateCamera.");
        }

        private static float ReadCameraScroll() => SorceryInput.CapturesScroll ? 0f : ZInput.GetMouseScrollWheel();
    }
}
