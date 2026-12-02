using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.UpdateAI))]
    internal static class AnomalyRepulsionAI
    {
        private const BindingFlags NativeInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Action<MonsterAI> Wake = (Action<MonsterAI>)Delegate.CreateDelegate(
            typeof(Action<MonsterAI>), typeof(MonsterAI).GetMethod("Wakeup", NativeInstance, null, Type.EmptyTypes, null));
        private static readonly Func<BaseAI, float, Vector3, bool> Flee = (Func<BaseAI, float, Vector3, bool>)Delegate.CreateDelegate(
            typeof(Func<BaseAI, float, Vector3, bool>), typeof(BaseAI).GetMethod("Flee", NativeInstance, null, new[] { typeof(float), typeof(Vector3) }, null));

        internal static bool CanRepel(Character.Faction faction) => faction != Character.Faction.Boss;

        private static void Postfix(BaseAI __instance, float __0, Character ___m_character, ref bool __result)
        {
            // The native base tick already ran upkeep and returns true only on the creature's owner.
            // Returning false here skips the derived attack/follow decision for this tick only.
            if (!__result || !___m_character || ___m_character is Player || ___m_character.IsDead()
                || !CanRepel(___m_character.m_faction)
                || !AnomalyNetwork.TryRepulsionThreat(__instance, out var threat)) return;
            if (__instance is MonsterAI monster && monster.IsSleeping()) Wake(monster);
            Flee(__instance, __0, threat);
            __result = false;
        }
    }
}
