using System;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class QuickThrowWorldSplit
    {
        internal ZDOID Child;
        internal uint SourceRevision,ChildRevision;
        internal bool Committed;

        internal void Execute(TelekinesisLease lease,int count)
        {
            var source=TelekinesisNetworkObject.Instance(lease.Object);
            var character=ZNetScene.instance.FindInstance(lease.Character);
            var player=character?character.GetComponent<Player>():null;
            var original=source?.Body.GetComponent<ItemDrop>();
            if(source==null || !player || !original || !source.View.IsOwner() || count<=1
                || original.m_itemData.m_stack!=count || original.m_itemData.m_shared.m_questItem)return;
            var data=original.m_itemData;
            ItemDrop shell=null;
            try
            {
                shell=InventoryQuickThrowExtraction.WorldShell(player,data);
                if(!shell)return;
                var target=TelekinesisTargets.Resolve(shell.GetComponent<Rigidbody>());
                if(target==null || !target.AllowsQuickThrow || !QuickThrowTargeting.Spatial(target,player.transform.position,
                    player.GetEyePoint(),lease.QuickRadius,lease.PlayerId,lease.Combat)
                    ||!source.View.IsOwner() ||!ReferenceEquals(original.m_itemData,data)||data.m_stack!=count)return;
                var zdo=target.View.GetZDO();
                zdo.Set(SorceryZdoKeys.Telekinesis.InventoryOperation,lease.Id);
                var unit=data.Clone();unit.m_stack=1;unit.m_equipped=false;
                // No callbacks between removing the unit and publishing it. Native
                // saves serialize these existing instances, never default prefab data.
                data.m_stack=count-1;shell.m_itemData=unit;
                Child=zdo.m_uid;Committed=true;
                ItemDrop.SaveToZDO(data,source.View.GetZDO());
                ItemDrop.SaveToZDO(unit,zdo);
                SourceRevision=source.View.GetZDO().DataRevision;ChildRevision=zdo.DataRevision;
                ZDOMan.instance.ForceSendZDO(source.View.GetZDO().m_uid);ZDOMan.instance.ForceSendZDO(Child);
            }
            finally
            {
                // After commit a save/network failure leaves the single real unit
                // in the world; it must never be reconstructed from the source.
                if(shell&&!Committed)ZNetScene.instance.Destroy(shell.gameObject);
            }
        }
    }
}
