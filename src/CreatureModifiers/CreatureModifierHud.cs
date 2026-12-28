using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // Presentation on existing native nameplates only. Restore before the
    // native update and on shutdown, so recycled/tamed/untagged plates retain
    // the game's own colors, visibility, name text and health smoothing.
    internal static class CreatureModifierHud
    {
        private static Harmony harmony;
        private static ManualLogSource log;
        private static SorceryEffectRegistry palette;
        private static FieldInfo huds, name, fast, friendlyFast, barImage;
        private static bool failed;
        private static readonly List<(Graphic Graphic, Color Before, Color Applied)> tinted =
            new List<(Graphic Graphic, Color Before, Color Applied)>();

        internal static void Install(SorceryEffectRegistry effects, ManualLogSource logger)
        {
            log = logger;
            try
            {
                var data = AccessTools.Inner(typeof(EnemyHud), "HudData");
                huds = AccessTools.Field(typeof(EnemyHud), "m_huds");
                name = data == null ? null : AccessTools.Field(data, "m_name");
                fast = data == null ? null : AccessTools.Field(data, "m_healthFast");
                friendlyFast = data == null ? null : AccessTools.Field(data, "m_healthFastFriendly");
                barImage = AccessTools.Field(typeof(GuiBar), "m_barImage");
                var update = AccessTools.Method(typeof(EnemyHud), "UpdateHuds");
                if (update == null || huds == null || !typeof(IDictionary).IsAssignableFrom(huds.FieldType)
                    || name == null || !typeof(Graphic).IsAssignableFrom(name.FieldType)
                    || fast == null || (!typeof(GuiBar).IsAssignableFrom(fast.FieldType)
                        && !typeof(Graphic).IsAssignableFrom(fast.FieldType)))
                    throw new InvalidOperationException("Native enemy HUD layout unavailable.");
                harmony = new Harmony(ModConstants.PluginGuid + ".creaturehud");
                harmony.Patch(update,
                    prefix: new HarmonyMethod(AccessTools.Method(typeof(CreatureModifierHud), nameof(Restore))),
                    postfix: new HarmonyMethod(AccessTools.Method(typeof(CreatureModifierHud), nameof(AfterUpdate))));
                palette = effects;
                failed = false;
            }
            catch (Exception error)
            {
                Uninstall();
                logger.LogWarning("Creature nameplate colors unavailable; native HUD remains active: " + error);
            }
        }

        private static void Tint(Graphic graphic, Color color)
        {
            if (!graphic) return;
            Color before = graphic.color;
            color.a = before.a;
            if (before == color) return;
            tinted.Add((graphic, before, color));
            graphic.color = color;
        }

        private static void TintBar(object value, Color color)
        {
            if (value is GuiBar bar && bar)
            {
                // Native GuiBar.SetColor targets the cached Image, not necessarily
                // a Graphic on the RectTransform itself.
                var image = barImage?.GetValue(bar) as Graphic;
                if (!image && bar.m_bar) image = bar.m_bar.GetComponent<Graphic>();
                Tint(image, color);
            }
            else if (value is Graphic graphic) Tint(graphic, color);
        }

        private static void Restore()
        {
            foreach (var entry in tinted)
                if (entry.Graphic && entry.Graphic.color == entry.Applied) entry.Graphic.color = entry.Before;
            tinted.Clear();
        }

        private static void AfterUpdate(EnemyHud __instance)
        {
            if (failed || palette == null) return;
            try
            {
                if (!(huds.GetValue(__instance) is IDictionary entries)) return;
                foreach (DictionaryEntry pair in entries)
                {
                    if (!(pair.Key is Character creature) || !CreatureModifierSystem.ValidCharacter(creature)) continue;
                    var ability = CreatureModifierRules.PrimaryAbility(CreatureModifierSystem.Flags(creature));
                    var style = palette.Resolve(ability);
                    if (style == null || pair.Value == null) continue;
                    Tint(name.GetValue(pair.Value) as Graphic, style.Primary);
                    TintBar(fast.GetValue(pair.Value), style.Primary);
                    TintBar(friendlyFast?.GetValue(pair.Value), style.Primary);
                    // The slow damage trail retains its native contrasting color.
                }
            }
            catch (Exception error)
            {
                failed = true; Restore();
                log.LogWarning("Creature nameplate colors disabled; native HUD remains active: " + error);
            }
        }

        internal static void Uninstall()
        {
            Restore(); palette = null;
            harmony?.UnpatchSelf(); harmony = null;
        }
    }
}
