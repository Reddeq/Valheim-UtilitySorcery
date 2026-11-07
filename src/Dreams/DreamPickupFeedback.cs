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
            var before = previous.content.finds.Find(f => f.id == target);
            var after = received.content.finds.Find(f => f.id == target);
            return before != null && !before.taken && after?.taken == true
                && before.prefab == after.prefab && before.amount == after.amount ? after : null;
        }

        internal static void Show(Player player, DreamFind find)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || !ZNet.instance || ZNet.instance.IsDedicated()) return;
            var item = player.GetInventory().GetAllItems().Find(i => i.m_dropPrefab && i.m_dropPrefab.name == find.prefab);
            if (item == null) return;
            player.ShowPickupMessage(item, find.amount);

            // Use the player's native pickup effects, but let ZNetView.Awake discard
            // their network views before any ZDO is created. TimedDestruction still
            // cleans up these local instances. Always restore the caller's setting.
            bool disabled = ZNetView.m_forceDisableInit;
            try
            {
                ZNetView.m_forceDisableInit = true;
                player.m_pickupEffects.Create(player.transform.position, Quaternion.identity);
            }
            finally { ZNetView.m_forceDisableInit = disabled; }
        }
    }
}
