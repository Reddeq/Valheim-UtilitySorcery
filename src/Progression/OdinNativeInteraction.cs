using System.Reflection;
using HarmonyLib;
using ReddeqsUtilitySorcery.Localization;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // The private apparition has no collision or networked Hoverable.
    // Use the ordinary HUD hover field with the same targeting predicate
    // as the existing interaction input interception.
    [HarmonyPatch(typeof(Hud), "UpdateCrosshair")]
    internal static class OdinNativeInteraction
    {
        private static readonly FieldInfo HoverName = AccessTools.Field(typeof(Hud), "m_hoverName");
        private static PropertyInfo textProperty;

        private static void Postfix(Hud __instance)
        {
            bool anomaly = Anomalies.AnomalyManager.CapturesInteraction(Player.m_localPlayer);
            if (!anomaly && !OdinAwakeningEncounter.CapturesInteraction(Player.m_localPlayer)) return;
            var hover = HoverName?.GetValue(__instance) as Component;
            if (!hover || global::Localization.instance == null) return;
            if (anomaly && !hover.gameObject.activeSelf) hover.gameObject.SetActive(true);
            if (!hover.gameObject.activeInHierarchy) return;
            // Keep compatibility with the game's actual text component type
            // (including TMP), without adding a separate text widget.
            if (textProperty == null || !textProperty.DeclaringType.IsInstanceOfType(hover))
                textProperty = AccessTools.Property(hover.GetType(), "text");
            if (textProperty == null || !textProperty.CanWrite) return;
            string prompt;
            if (Anomalies.AnomalyManager.TryRewardHover(Player.m_localPlayer,out var runeName))
                prompt=SorceryLocalization.Translate(runeName)+"\n"+global::Localization.instance.Localize(
                    "[<color=yellow><b>$KEY_Use</b></color>] - "+SorceryLocalizationKeys.UI.TranceLearn);
            else prompt = global::Localization.instance.Localize(
                "[<color=yellow><b>$KEY_Use</b></color>] - " + SorceryLocalizationKeys.Messages.OdinTouch);
            textProperty.SetValue(hover, prompt);
        }
    }
}
