using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class TelekinesisLaunchCost
    {
        internal static bool Apply(ItemDrop.ItemData item)
        {
            if(item.m_shared.m_useDurability)
            {
                item.m_durability=RemainingDurability(item.m_durability);
                return item.m_durability==0 && item.m_shared.m_destroyBroken;
            }
            if(!TelekinesisThrowDamage.Consumable(item))return false;
            item.m_stack=Math.Max(0,item.m_stack-1);
            return item.m_stack==0;
        }
        internal static void Expected(ItemDrop.ItemData item,out int count,out float durability,out bool destroy)
        {
            count=item.m_stack;durability=item.m_durability;destroy=false;
            if(item.m_shared.m_useDurability)
            {durability=RemainingDurability(durability);destroy=durability==0&&item.m_shared.m_destroyBroken;}
            else if(TelekinesisThrowDamage.Consumable(item)){count=Math.Max(0,count-1);destroy=count==0;}
        }
        // Native ItemData.Save truncates durability*100 to an integer. Use its
        // persisted precision, then compensate float representation on writing;
        // e.g. 1.01 - 1 must save as .01 rather than truncate to zero.
        internal static float RemainingDurability(float value)=>(float)(Math.Max(0,Math.Round((double)value*100)-100)/100);
        internal static float ForNativeWrite(float value)
        {
            var cents=Math.Round((double)value*100);var encoded=(float)(cents/100);
            if(encoded>=0 && encoded<1000000 && (int)(encoded*100)<cents)
                encoded=BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(encoded)+1);
            return encoded;
        }
        internal static void Save(ItemDrop.ItemData item,ZDO zdo)
        {
            var durability=item.m_durability;
            try {item.m_durability=ForNativeWrite(durability);ItemDrop.SaveToZDO(item,zdo);}
            finally {item.m_durability=durability;}
        }
        internal static bool ChargedZero(ZNetView view)
        {
            if(!view||!view.IsValid())return false;
            var zdo=view.GetZDO();var lease=TelekinesisNetworkManager.Locked(zdo.m_uid);
            return lease!=null && (lease.Phase==TelekinesisPhase.Launched || lease.Phase==TelekinesisPhase.Settling)
                &&zdo.GetString(Core.SorceryZdoKeys.Telekinesis.CommittedLease,"")==lease.Id;
        }
    }
}
