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
                    HadData = __instance.m_customData.TryGetValue(SorcerySaveKeys.Progression, out var json),
                    Json = json
                };
                __state.HadResource = __instance.m_customData.TryGetValue(Concentration.ConcentrationService.SaveKey, out __state.Resource);
                __instance.m_customData.Remove(Concentration.ConcentrationService.SaveKey);
                __instance.m_customData.Remove(SorcerySaveKeys.Progression);
            }
            private static Exception Finalizer(Player __instance, PreviousData __state, Exception __exception)
            {
                // Native load failures propagate, but must not destroy the previous payload.
                if (__exception != null && __state != null && __state.HadData)
                    __instance.m_customData[SorcerySaveKeys.Progression] = __state.Json;
                if (__exception != null && __state != null && __state.HadResource)
                    __instance.m_customData[Concentration.ConcentrationService.SaveKey] = __state.Resource;
                return __exception;
            }
        }
        private sealed class PreviousData
        {
            internal bool HadData;
            internal string Json;
            internal bool HadResource;
            internal string Resource;
        }
    }
}
