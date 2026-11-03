using System;
using System.Collections.Generic;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Dreams
{
    [HarmonyPatch(typeof(Player), nameof(Player.Load))]
    internal static class DreamLoadHooks
    {
        // Matches SorceryPersistenceHooks.CharacterLoad. This clears STALE MEMORY
        // on a reused Player, never the saved profile/package or any file. Verified
        // installed native Load IL_046e..0487 reads every saved customData key/value
        // from its ZPackage and sets m_customData[key] AFTER this prefix. A regression
        // check in DreamPersistenceChecks verifies that rehydration call. Without
        // clearing old memory, loading a different character lacking these keys
        // retains the previous character's archive and death receipts.
        private static void Prefix(Player __instance, out Dictionary<string, string> __state)
        {
            __state = new Dictionary<string, string>();
            foreach (var key in new[] { DreamPersistence.RunsKey, DreamPersistence.DeathsKey })
            {
                if (__instance.m_customData.TryGetValue(key, out var value)) __state[key] = value;
                __instance.m_customData.Remove(key);
            }
        }
        private static Exception Finalizer(Player __instance, Dictionary<string, string> __state, Exception __exception)
        {
            // Success keeps the newly loaded character's keys supplied by native
            // Load. On failure preserve the previous in-memory payload as well.
            if (__exception != null && __state != null)
                foreach (var pair in __state) __instance.m_customData[pair.Key] = pair.Value;
            return __exception;
        }
    }
}
