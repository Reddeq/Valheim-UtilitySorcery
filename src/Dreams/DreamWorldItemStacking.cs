using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Dreams
{
    [HarmonyPatch(typeof(ItemDrop), "AutoStackItems")]
    internal static class DreamWorldItemStacking
    {
        internal static bool Allowed(ItemDrop.ItemData left, DreamSpawnScope.Stamp a, ItemDrop.ItemData right, DreamSpawnScope.Stamp b)
        {
            if (DreamItemProvenance.OrdinaryWorld(a.Id, a.Floor, a.Revision) && DreamItemProvenance.OrdinaryWorld(b.Id, b.Floor, b.Revision))
                return DreamItemBoundary.Admit(null, left) && DreamItemBoundary.Admit(null, right);
            if (!a.Valid || !b.Valid || !DreamItemProvenance.SameWorld(a.Id, a.Floor, a.Revision, b.Id, b.Floor, b.Revision)
                || DreamItemBoundary.Fragment(left) || DreamItemBoundary.Fragment(right)) return false;
            return DreamItemProvenance.EstablishWorld(left, a)
                && DreamItemProvenance.EstablishWorld(right, b)
                && DreamItemProvenance.Complete(left, a.Id) && DreamItemProvenance.Complete(right, b.Id);
        }
        private static bool Different(string leftName, string rightName, ItemDrop left, ItemDrop right)
            => leftName != rightName || !Allowed(left.m_itemData, DreamSpawnScope.Source(left), right.m_itemData, DreamSpawnScope.Source(right));

        // Native auto-stack compares names/quality and destroys the absorbed drop.
        // Add origin to that comparison; do not replace its search, amounts or saves.
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> input, MethodBase __originalMethod)
        {
            var candidate = __originalMethod.GetMethodBody().LocalVariables.Single(v => v.LocalType == typeof(ItemDrop));
            int replaced = 0;
            foreach (var code in input)
            {
                if (code.opcode != OpCodes.Call || !(code.operand is MethodInfo method) || method.DeclaringType != typeof(string) || method.Name != "op_Inequality")
                { yield return code; continue; }
                var owner = new CodeInstruction(code) { opcode = OpCodes.Ldarg_0, operand = null };
                var compare = new CodeInstruction(OpCodes.Call, typeof(DreamWorldItemStacking).GetMethod(nameof(Different), BindingFlags.Static | BindingFlags.NonPublic));
                for (int i = owner.blocks.Count - 1; i >= 0; i--)
                    if (owner.blocks[i].blockType == ExceptionBlockType.EndExceptionBlock)
                    { compare.blocks.Insert(0, owner.blocks[i]); owner.blocks.RemoveAt(i); }
                yield return owner;
                yield return candidate.LocalIndex <= byte.MaxValue ? new CodeInstruction(OpCodes.Ldloc_S, (byte)candidate.LocalIndex)
                    : new CodeInstruction(OpCodes.Ldloc, (short)candidate.LocalIndex);
                yield return compare;
                replaced++;
            }
            if (replaced != 1) throw new InvalidOperationException("Unsupported native ItemDrop auto-stack comparison: " + replaced);
        }
    }
}
