using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class RecallEquipment
    {
        internal static void TryEquip(Player player,ItemDrop.ItemData original,ManualLogSource log)
        {
            // Inventory callbacks may already have equipped something or moved the
            // recovered item elsewhere. Recheck at the point of native EquipItem.
            try
            {
                if(!player||original==null)return;
                var type=original.m_shared.m_itemType;
                var oneHanded=type==ItemDrop.ItemData.ItemType.OneHandedWeapon||type==ItemDrop.ItemData.ItemType.Tool;
                var rightWeapon=oneHanded||type==ItemDrop.ItemData.ItemType.TwoHandedWeapon||type==ItemDrop.ItemData.ItemType.Attach_Atgeir;
                var left=player.LeftItem;
                var leftCompatible=left==null||oneHanded&&left.m_shared.m_itemType==ItemDrop.ItemData.ItemType.Shield;
                if(!RecallReturnPath.CanEquip(true,PlayerAuthority.IsLocalOwner(player)&&!player.IsDead()&&!player.IsTeleporting(),
                    player.GetInventory().ContainsItem(original),player.RightItem==null,leftCompatible,rightWeapon))return;
                if(player.InAttack()||player.InDodge())
                {
                    if(!player.GetComponent<RecallEquipWaiter>())player.gameObject.AddComponent<RecallEquipWaiter>().Initialize(player,original,log);
                    return;
                }
                player.EquipItem(original,false);
            }
            catch(Exception error)
            {
                // Equipping is outside the committed transfer. A modded equip
                // failure must never roll the recovered weapon back into the world.
                log.LogError("Recall recovered the original item, but automatic equip failed: "+error);
            }
        }
    }
    internal sealed class RecallEquipWaiter : MonoBehaviour
    {
        private Player player;
        private ItemDrop.ItemData item;
        private ManualLogSource log;
        private float expires,next;
        internal void Initialize(Player player,ItemDrop.ItemData item,ManualLogSource log)
        {this.player=player;this.item=item;this.log=log;expires=Time.unscaledTime+3;}
        private void Update()
        {
            if(Time.unscaledTime<next)return;next=Time.unscaledTime+0.1f;
            if(!PlayerAuthority.IsLocalOwner(player)||player.IsDead()||player.IsTeleporting()||player.RightItem!=null
                ||!player.GetInventory().ContainsItem(item)||Time.unscaledTime>=expires){Destroy(this);return;}
            if(player.InAttack()||player.InDodge())return;
            RecallEquipment.TryEquip(player,item,log);Destroy(this);
        }
    }
}
