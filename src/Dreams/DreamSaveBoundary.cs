using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Projection changes only reads in native Save. Live Player is never swapped for serialization.
    [HarmonyPatch(typeof(Player), nameof(Player.Save))]
    internal static class DreamSaveBoundary
    {
        internal static bool Ready { get; private set; }
        internal const int SupportedPlayerVersion = 34;
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var original = new List<CodeInstruction>(instructions);
            var result = new List<CodeInstruction>();
            int inventory = 0, foods = 0, resources = 0, guardian = 0;
            foreach (var source in original)
            {
                var code = new CodeInstruction(source);
                string replacement = null;
                if (code.opcode == OpCodes.Ldfld && code.operand is FieldInfo field)
                {
                    if (field.DeclaringType == typeof(Humanoid) && field.Name == "m_inventory") { replacement = nameof(Inventory); inventory++; }
                    if (field.DeclaringType == typeof(Player) && field.Name == "m_foods") { replacement = nameof(Foods); foods++; }
                    if (field.DeclaringType == typeof(Player) && field.Name == "m_guardianPowerCooldown") { replacement = nameof(Guardian); guardian++; }
                }
                if ((code.opcode == OpCodes.Call || code.opcode == OpCodes.Callvirt) && code.operand is MethodInfo method
                    && method.ReturnType == typeof(float) && method.GetParameters().Length == 0
                    && (method.DeclaringType == typeof(Character) || method.DeclaringType == typeof(Player)))
                {
                    switch (method.Name)
                    {
                        case "GetHealth": replacement = nameof(Health); break;
                        case "GetMaxHealth": replacement = nameof(MaxHealth); break;
                        case "GetStamina": replacement = nameof(Stamina); break;
                        case "GetMaxStamina": replacement = nameof(MaxStamina); break;
                        case "GetEitr": replacement = nameof(Eitr); break;
                        case "GetMaxEitr": replacement = nameof(MaxEitr); break;
                    }
                    if (replacement != null) resources++;
                }
                if (replacement != null)
                { code.opcode = OpCodes.Call; code.operand = typeof(DreamSaveBoundary).GetMethod(replacement, BindingFlags.Static | BindingFlags.NonPublic); }
                result.Add(code);
            }
            // Counts alone would miss a future native version adding persisted fields.
            var supportedVersion = original.Count > 1 && (original[1].opcode == OpCodes.Ldc_I4_S || original[1].opcode == OpCodes.Ldc_I4)
                && Convert.ToInt32(original[1].operand) == SupportedPlayerVersion;
            Ready = supportedVersion && inventory == 1 && foods == 2 && resources == 6 && guardian == 1;
            if (!Ready)
            {
                DreamRunManager.Current?.UnsupportedSaveLayout();
                return original; // Keep ordinary saves/other abilities working; entry checks Ready.
            }
            return result;
        }
        private static DreamCharacterContext Context(object player) => ReferenceEquals(DreamCharacterContext.Current?.Player, player) ? DreamCharacterContext.Current : null;
        private static Inventory Inventory(Humanoid player) => Context(player)?.RealInventory ?? player.GetInventory();
        private static List<Player.Food> Foods(Player player) => Context(player)?.RealFoods ?? player.GetFoods();
        private static float Guardian(Player player) => Context(player)?.Real.guardianCooldown ?? player.m_guardianPowerCooldown;
        private static float Health(Character player) => Context(player)?.Real.health ?? player.GetHealth();
        private static float MaxHealth(Character player) => Context(player)?.Real.maxHealth ?? player.GetMaxHealth();
        private static float Stamina(Player player) => Context(player)?.Real.stamina ?? player.GetStamina();
        private static float MaxStamina(Character player) => Context(player)?.Real.maxStamina ?? player.GetMaxStamina();
        private static float Eitr(Player player) => Context(player)?.Real.eitr ?? player.GetEitr();
        private static float MaxEitr(Character player) => Context(player)?.Real.maxEitr ?? player.GetMaxEitr();

        [HarmonyPatch(typeof(PlayerProfile), nameof(PlayerProfile.SetLogoutPoint))]
        private static class LogoutPosition
        {
            private static void Prefix(ref UnityEngine.Vector3 point)
            {
                if (DreamRoomShowroom.Current?.SavePosition is UnityEngine.Vector3 showroomOrigin) { point = showroomOrigin; return; }
                var context = DreamCharacterContext.Current;
                if (context != null) point = context.Real.position;
                else if (DreamRunManager.Current && DreamRunManager.Current.OrdinarySavePosition is UnityEngine.Vector3 ordinary) point = ordinary;
            }
        }
    }
}
