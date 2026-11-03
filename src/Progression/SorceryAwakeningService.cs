using System;
using System.Collections.Generic;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Equipment;

namespace ReddeqsUtilitySorcery.Progression
{
    // Permanent character state only. Renderer visibility is never a casting/stat gate.
    internal sealed class SorceryAwakeningService : IDisposable
    {
        internal static SorceryAwakeningService Current { get; private set; }
        private readonly SorceryPersistence persistence;
        private readonly ModConfig config;
        private readonly HashSet<Player> loading = new HashSet<Player>();

        internal SorceryAwakeningService(SorceryPersistence persistence, ModConfig config)
        {
            this.persistence = persistence; this.config = config; Current = this;
            persistence.Changed += Recalculate;
            config.SorcerersMarkEitrBonus.SettingChanged += ConfigChanged;
        }
        internal bool IsAwakened(Player player) => persistence.IsAwakened(player);
        internal float GetMarkEitrBonus(Player player) => persistence.MarkEitrBonus(player, config.SorcerersMarkEitrBonus.Value);
        internal bool IsMarkVisible(Player player) => persistence.IsMarkVisible(player);
        internal bool SetMarkVisible(Player player, bool visible) =>
            persistence.Update(player, data => SorceryProgression.SetMarkVisible(data, visible));
        internal static bool IsPublishedAwakened(ZDO character) =>
            character != null && character.GetBool(SorceryZdoKeys.SorcerersMark.Awakened, false);
        internal static bool IsPublishedVisible(ZDO character) => IsPublishedAwakened(character)
            && character.GetBool(SorceryZdoKeys.SorcerersMark.Visible, true);
        internal void Publish(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || loading.Contains(player)) return;
            var zdo = player.GetComponent<ZNetView>().GetZDO();
            var awakened = IsAwakened(player);
            var visible = IsMarkVisible(player);
            if (zdo.GetBool(SorceryZdoKeys.SorcerersMark.Awakened, false) != awakened)
                zdo.Set(SorceryZdoKeys.SorcerersMark.Awakened, awakened);
            if (zdo.GetBool(SorceryZdoKeys.SorcerersMark.Visible, true) != visible)
                zdo.Set(SorceryZdoKeys.SorcerersMark.Visible, visible);
        }
        internal void BeginLoad(Player player) => loading.Add(player);
        internal void EndLoad(Player player, bool success)
        {
            loading.Remove(player);
            if (success) Recalculate(player);
        }
        private void ConfigChanged(object sender, EventArgs args) => Recalculate(Player.m_localPlayer);
        internal void Recalculate(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || loading.Contains(player)) return;
            Publish(player);
            Concentration.ConcentrationService.Current?.Recalculate(player);
            player.GetComponent<SorcerersMarkVisualController>()?.Refresh();
        }
        public void Dispose()
        {
            persistence.Changed -= Recalculate;
            config.SorcerersMarkEitrBonus.SettingChanged -= ConfigChanged;
            if (Current == this) Current = null;
            loading.Clear();
            // Hooks are removed first, so this removes our computed bonus without a refill.
            Recalculate(Player.m_localPlayer);
        }
    }
}
