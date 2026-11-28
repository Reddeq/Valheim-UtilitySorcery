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
        private readonly HashSet<Player> loading = new HashSet<Player>();

        internal SorceryAwakeningService(SorceryPersistence persistence)
        {
            this.persistence = persistence; Current = this;
            persistence.Changed += Recalculate;
        }
        internal bool IsAwakened(Player player) => persistence.IsAwakened(player);
        internal bool NeedsOdinEncounter(Player player) => persistence.NeedsOdinEncounter(player);
        internal static bool IsPublishedOdinPending(ZDO character) => character != null
            && character.GetBool(SorceryZdoKeys.SorcerersMark.OdinEncounterPending, false);
        // Only the encounter controller may call this after its final interaction.
        // No RPC or console command exposes the grant.
        internal bool CompleteOdinAwakening(Player player) =>
            PlayerAuthority.IsLocalOwner(player) && PlayerAuthority.IsWorldReady
            && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene()
            && persistence.Update(player, SorceryProgression.AwakenFromOdin);
        internal bool GrantMissingClairvoyance(Player player) =>
            PlayerAuthority.IsLocalOwner(player) && PlayerAuthority.IsWorldReady
            && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene()
            && persistence.Update(player, SorceryProgression.GrantClairvoyance);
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
            var pending = NeedsOdinEncounter(player);
            if (zdo.GetBool(SorceryZdoKeys.SorcerersMark.OdinEncounterPending, false) != pending)
                zdo.Set(SorceryZdoKeys.SorcerersMark.OdinEncounterPending, pending);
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
            if (Current == this) Current = null;
            loading.Clear();
            // Publish the remaining permanent state during teardown.
            Recalculate(Player.m_localPlayer);
        }
    }
}
