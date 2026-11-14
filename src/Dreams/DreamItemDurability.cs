using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Dreams
{
    [HarmonyPatch]
    internal static class DreamItemDurability
    {
        private static readonly FieldInfo Durability = typeof(ItemDrop.ItemData).GetField(nameof(ItemDrop.ItemData.m_durability));
        private static readonly FieldInfo AttackCharacter = typeof(Attack).GetField("m_character", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo Write = typeof(DreamItemDurability).GetMethod(nameof(WriteDurability), BindingFlags.Static | BindingFlags.NonPublic);

        internal static float AfterWear(float current, float proposed, bool dream)
            => dream && proposed < current ? current : proposed;

        // Telekinesis settles dropped items on the server, where there is no local
        // character context. The existing saved item tag identifies that inventory.
        internal static bool IsDreamItem(ItemDrop.ItemData item)
            => item.m_customData.TryGetValue(DreamItemBoundary.ItemTag, out var run) && Guid.TryParseExact(run, "N", out _);

        private static void WriteDurability(ItemDrop.ItemData item, float proposed, Humanoid owner)
            => item.m_durability = AfterWear(item.m_durability, proposed, DreamCharacterContext.IsDreamInventory(owner as Player));

        internal static IEnumerable<MethodBase> TargetMethods()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            yield return typeof(Humanoid).GetMethod("DrainEquipedItemDurability", flags);
            yield return typeof(Humanoid).GetMethod("BlockAttack", flags);
            yield return typeof(Player).GetMethod("UpdatePlacement", flags);
            yield return typeof(Player).GetMethod("Repair", flags);
            yield return typeof(Player).GetMethod("DamageArmorDurability", flags);
            yield return typeof(Attack).GetMethod("ProjectileAttackTriggered", flags);
            yield return typeof(Attack).GetMethod("DoNonAttack", flags);
            yield return typeof(Attack).GetMethod("DoAreaAttack", flags);
            yield return typeof(Attack).GetMethod("DoMeleeAttack", flags);
        }

        // Valheim writes the ItemData field directly in these methods. Replace
        // only those writes; damage, stamina, ammo, blocking and tool actions stay native.
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            int replaced = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.opcode != OpCodes.Stfld || !Equals(instruction.operand, Durability))
                { yield return instruction; continue; }
                var owner = new CodeInstruction(instruction) { opcode = OpCodes.Ldarg_0, operand = null };
                var write = new CodeInstruction(OpCodes.Call, Write);
                for (int i = owner.blocks.Count - 1; i >= 0; i--)
                {
                    if (owner.blocks[i].blockType != ExceptionBlockType.EndExceptionBlock) continue;
                    write.blocks.Insert(0, owner.blocks[i]); owner.blocks.RemoveAt(i);
                }
                yield return owner;
                if (__originalMethod.DeclaringType == typeof(Attack)) yield return new CodeInstruction(OpCodes.Ldfld, AttackCharacter);
                yield return write;
                replaced++;
            }
            if (replaced == 0) throw new InvalidOperationException("Dream durability hook found no native durability write in " + __originalMethod);
        }
    }
}
