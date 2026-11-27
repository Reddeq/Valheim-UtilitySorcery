using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // Do not disable tutorial settings, clear RavenText queues or mark entries
    // seen. Only suspend the native raven's choice and spawning while the
    // local guide/Odin is present. The private guide has no Raven component.
    [HarmonyPatch]
    internal static class OdinTutorialSuspension
    {
        private const BindingFlags Methods = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool warned;

        private static IEnumerable<MethodBase> TargetMethods() =>
            typeof(Raven).GetMethods(Methods).Where(m =>
                (m.Name == "GetBestText" && !m.ReturnType.IsValueType && m.ReturnType != typeof(void))
                || m.Name == "Spawn");

        private static bool Prepare() => TargetMethods().Any();

        [HarmonyPriority(Priority.First)]
        private static bool Prefix() => !OdinAwakeningEncounter.IsEncounterActive;

        internal static void DismissExisting()
        {
            // Existing vanilla ravens should leave through their own lifecycle
            // if the runtime exposes it. Never touch prefab assets or disable
            // the entire tutorial manager; future messages remain queued.
            try
            {
                var spawned = typeof(Raven).GetMethod("IsSpawned", Methods, null, Type.EmptyTypes, null);
                var despawn = typeof(Raven).GetMethod("Despawn", Methods | BindingFlags.IgnoreCase, null, Type.EmptyTypes, null);
                if (spawned == null || spawned.ReturnType != typeof(bool) || despawn == null)
                {
                    if (!warned) Debug.LogWarning("[AwakeningPath] Native raven dismissal API unavailable; new spawns suspended, existing raven follows native lifecycle.");
                    warned = true;
                    return;
                }
                foreach (var raven in UnityEngine.Object.FindObjectsByType<Raven>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (raven && (bool)spawned.Invoke(raven, null)) despawn.Invoke(raven, null);
            }
            catch (Exception error)
            {
                if (!warned) Debug.LogWarning("[AwakeningPath] Native raven dismissal: " + error.Message);
                warned = true;
            }
        }
    }
}
