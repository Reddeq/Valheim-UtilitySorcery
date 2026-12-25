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
                __state.HadBackup = __instance.m_customData.TryGetValue(SorcerySaveKeys.ProgressionBackup, out __state.Backup);
                __instance.m_customData.Remove(SorcerySaveKeys.ProgressionBackup);
                __state.HadV4Backup = __instance.m_customData.TryGetValue(SorcerySaveKeys.ProgressionV4Backup, out __state.V4Backup);
                __instance.m_customData.Remove(SorcerySaveKeys.ProgressionV4Backup);
                __state.HadV5Backup = __instance.m_customData.TryGetValue(SorcerySaveKeys.ProgressionV5Backup, out __state.V5Backup);
                __instance.m_customData.Remove(SorcerySaveKeys.ProgressionV5Backup);
                __state.HadV6Backup = __instance.m_customData.TryGetValue(SorcerySaveKeys.ProgressionV6Backup, out __state.V6Backup);
                __instance.m_customData.Remove(SorcerySaveKeys.ProgressionV6Backup);
                __instance.m_customData.Remove(SorcerySaveKeys.Progression);
            }
            private static Exception Finalizer(Player __instance, PreviousData __state, Exception __exception)
            {
                // Native load failures propagate, but must not destroy the previous payload.
                if (__exception != null && __state != null && __state.HadData)
                    __instance.m_customData[SorcerySaveKeys.Progression] = __state.Json;
                if (__exception != null && __state != null && __state.HadResource)
                    __instance.m_customData[Concentration.ConcentrationService.SaveKey] = __state.Resource;
                if (__exception != null && __state != null && __state.HadBackup)
                    __instance.m_customData[SorcerySaveKeys.ProgressionBackup] = __state.Backup;
                if (__exception != null && __state != null && __state.HadV4Backup)
                    __instance.m_customData[SorcerySaveKeys.ProgressionV4Backup] = __state.V4Backup;
                if (__exception != null && __state != null && __state.HadV5Backup)
                    __instance.m_customData[SorcerySaveKeys.ProgressionV5Backup] = __state.V5Backup;
                if (__exception != null && __state != null && __state.HadV6Backup)
                    __instance.m_customData[SorcerySaveKeys.ProgressionV6Backup] = __state.V6Backup;
                return __exception;
            }
        }
        private sealed class PreviousData
        {
            internal bool HadData;
            internal string Json;
            internal bool HadResource;
            internal string Resource;
            internal bool HadBackup;
            internal string Backup;
            internal bool HadV4Backup;
            internal string V4Backup;
            internal bool HadV5Backup;
            internal string V5Backup;
            internal bool HadV6Backup;
            internal string V6Backup;
        }
    }
}
