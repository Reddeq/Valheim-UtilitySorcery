using System.Linq;
using ReddeqsUtilitySorcery.Localization;

namespace ReddeqsUtilitySorcery.Progression
{
    internal static class OdinNativeTutorial
    {
        internal const string Key = "reddequs_awakening_trance_tutorial";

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
                player.m_shownTutorials.Remove(Key);
            }
            // Native Hugin handles spawning, interaction, speech, the
            // compendium and ordinary tutorial preferences. No duplicate actor.
            tutorial.ShowText(Key, true);
            return true;
        }

        internal static void ClearPending()
        {
            Raven.m_tempTexts?.RemoveAll(t => t != null && t.m_key == Key);
        }
    }
}
