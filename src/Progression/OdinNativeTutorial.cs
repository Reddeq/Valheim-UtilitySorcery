using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using ReddeqsUtilitySorcery.Localization;

namespace ReddeqsUtilitySorcery.Progression
{
    internal static class OdinNativeTutorial
    {
        internal const string Key = "reddequs_awakening_trance_tutorial";
        private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool warnedSeen, warnedPending;

        // Some Valheim reference assemblies omit non-public game fields.
        // Resolve these optional debug replay helpers at runtime; the normal
        // native Tutorial.ShowText path does not depend on either field.
        internal static void ResetSeen(Player player)
        {
            try
            {
                var field = typeof(Player).GetField("m_shownTutorials", InstanceFields);
                if (field?.GetValue(player) is ICollection<string> seen)
                {
                    seen.Remove(Key);
                    return;
                }
            }
            catch (Exception error)
            {
                if (!warnedSeen) Debug.LogWarning("[AwakeningPath] Tutorial replay seen-state access: " + error.Message);
                warnedSeen = true;
                return;
            }
            if (!warnedSeen) Debug.LogWarning("[AwakeningPath] Native tutorial seen-state unavailable; replay may remain suppressed.");
            warnedSeen = true;
        }

        internal static void RemoveMatchingPending(IList entries)
        {
            if (entries == null) return;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                if (entry == null) continue;
                var field = entry.GetType().GetField("m_key", InstanceFields);
                if (field?.GetValue(entry) is string key && string.Equals(key, Key, StringComparison.Ordinal))
                    entries.RemoveAt(i);
            }
        }

        internal static bool Show(Player player, string abilityKey, bool replay)
        {
            if (!player || player != Player.m_localPlayer || !Tutorial.instance) return false;
            var tutorial = Tutorial.instance;
            var entry = tutorial.m_texts.FirstOrDefault(t => t != null && t.m_name == Key);
            if (entry == null)
            {
                entry = new Tutorial.TutorialText { m_name = Key };
                tutorial.m_texts.Add(entry);
            }
            entry.m_label = SorceryLocalization.Translate(SorceryLocalizationKeys.Messages.OdinTutorialTopic);
            entry.m_topic = entry.m_label;
            entry.m_text = SorceryLocalization.Format(SorceryLocalizationKeys.Messages.OdinTutorial, abilityKey);
            if (replay)
            {
                ClearPending();
                ResetSeen(player);
            }
            // Native Hugin handles spawning, interaction, speech, the
            // compendium and ordinary tutorial preferences. No duplicate actor.
            tutorial.ShowText(Key, true);
            return true;
        }

        internal static void ClearPending()
        {
            try
            {
                var field = typeof(Raven).GetField("m_tempTexts", StaticFields);
                if (field?.GetValue(null) is IList entries)
                {
                    RemoveMatchingPending(entries);
                    return;
                }
                if (field != null && field.GetValue(null) == null) return;
            }
            catch (Exception error)
            {
                if (!warnedPending) Debug.LogWarning("[AwakeningPath] Tutorial queue access: " + error.Message);
                warnedPending = true;
                return;
            }
            if (!warnedPending) Debug.LogWarning("[AwakeningPath] Native tutorial queue unavailable; replay cleanup skipped.");
            warnedPending = true;
        }
    }
}
