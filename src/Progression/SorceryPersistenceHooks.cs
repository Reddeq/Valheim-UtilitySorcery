using System;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Progression
{
    internal static class SorceryPersistenceHooks
    {
        // Verified Player.Load populates m_customData without clearing it. A reused
        // Player could otherwise retain a previous character's key when the next save
        // has no Sorcery data. Clear only our key before native load, never other mods'.
        [HarmonyPatch(typeof(Player), nameof(Player.Load))]
        private static class CharacterLoad
        {
            private static void Prefix(Player __instance, out PreviousData __state)
            {
                __state = new PreviousData
                {
                    HadData = __instance.m_customData.TryGetValue(ModConstants.PlayerDataKey, out var json),
                    Json = json
                };
                __instance.m_customData.Remove(ModConstants.PlayerDataKey);
            }
            private static Exception Finalizer(Player __instance, PreviousData __state, Exception __exception)
            {
                // Native load failures propagate, but must not destroy the previous payload.
                if (__exception != null && __state != null && __state.HadData)
                    __instance.m_customData[ModConstants.PlayerDataKey] = __state.Json;
                return __exception;
            }
        }
        private sealed class PreviousData
        {
            internal bool HadData;
            internal string Json;
        }
    }
}
