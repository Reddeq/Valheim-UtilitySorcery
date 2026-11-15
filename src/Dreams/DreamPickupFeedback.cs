using System;
using System.Linq;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamPickupFeedback
    {
        internal static DreamFind ConfirmedFind(DreamRun previous, DreamRun received, string request, string operation, string target)
        {
            if (operation != "loot" || string.IsNullOrEmpty(request) || string.IsNullOrEmpty(target)
                || previous?.content == null || received?.content == null
                || previous.id != received.id || previous.floor != received.floor || previous.revision != received.revision
                || previous.content.operations.Contains(request) || !received.content.operations.Contains(request)) return null;
            var before = DreamFloorContent.AllFinds(previous.content).FirstOrDefault(f => f.id == target);
            var after = DreamFloorContent.AllFinds(received.content).FirstOrDefault(f => f.id == target);
            // Death drops can appear in the floor ZDO after our last run reply.
            // The authenticated operation receipt still proves this exact pickup.
            if (before == null && after?.taken == true && (after.prefab == DreamFragments.Prefab
                || DreamEnemyLoot.Drops(received.content).Contains(after))) return after;
            return before != null && !before.taken && after?.taken == true
                && before.prefab == after.prefab && before.amount == after.amount ? after : null;
        }

        internal static void Show(Player player, DreamFind find)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || !ZNet.instance || ZNet.instance.IsDedicated()) return;
            var item = player.GetInventory().GetAllItems().Find(i => i.m_dropPrefab && i.m_dropPrefab.name == find.prefab);
            if (item == null) return;
            player.ShowPickupMessage(item, find.amount);

            var sound = ZNetScene.instance ? ZNetScene.instance.GetPrefab("sfx_pickable_pick") : null;
            if (!sound) throw new InvalidOperationException("Native stone pickup sound is unavailable: sfx_pickable_pick");
            // Pickable_Stone uses this SFX. Suppress its ZNetView before any ZDO
            // is created; its native TimedDestruction still cleans up the instance.
            bool disabled = ZNetView.m_forceDisableInit;
            try
            {
                ZNetView.m_forceDisableInit = true;
                var instance = UnityEngine.Object.Instantiate(sound, player.transform.position, Quaternion.identity);
                // This is a local receipt cue: camera zoom must not make it inaudible.
                instance.GetComponent<AudioSource>().spatialBlend = 0;
            }
            finally { ZNetView.m_forceDisableInit = disabled; }
        }
    }
}
