using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Optional augmentation of the existing throw lease, not a separate cast.
    // Native Projectile hooks remain independent.
    internal static class TelekinesisThrowImpulse
    {
        internal static bool Affordable(float available,float baseCost,float extraCost)
            => ImpulseRules.CanPay(available,baseCost)&&ImpulseRules.CanPay(available,extraCost)
                && extraCost>0&&ImpulseRules.CanPay(available,baseCost+extraCost);
        internal static void Publish(Player player)
        {
            if(!PlayerAuthority.IsLocalOwner(player))return;
            var zdo=player.GetComponent<ZNetView>().GetZDO();
            var available=ImpulseService.Current?.ThrowAvailable(player)==true;
            if(zdo.GetBool(SorceryZdoKeys.Impulse.ThrowAvailable,false)==available)return;
            zdo.Set(SorceryZdoKeys.Impulse.ThrowAvailable,available);
            ZDOMan.instance?.ForceSendZDO(zdo.m_uid);
        }
        internal static bool Wants(Player player,bool quick)
        {
            if(ImpulseService.Current?.ThrowAvailable(player)!=true)return false;
            var resource=Concentration.ConcentrationService.Current;
            var baseCost=AbilityBalanceRuntime.Get(player,AbilityIds.Telekinesis,quick?ModifierIds.QuickThrow:null).Cost;
            var extra=AbilityBalanceRuntime.Get(player,AbilityIds.Telekinesis,ModifierIds.Impulse).Cost;
            return resource?.CanSpend(player,baseCost+extra)==true;
        }
        internal static void Authorize(TelekinesisLease lease,ZDO character)
        {
            lease.ClearImpulse();
            if(!lease.ImpulseRequested||character==null||ImpulseService.Current?.Config.Enabled.Value!=true
                ||!character.GetBool(SorceryZdoKeys.Impulse.ThrowAvailable,false))return;
            var extra=AbilityBalance.Calculate(AbilityIds.Telekinesis,ModifierIds.Impulse,0,lease.Skill);
            var baseCost=AbilityBalance.Calculate(AbilityIds.Telekinesis,lease.Quick?ModifierIds.QuickThrow:null,0,lease.Skill).Cost;
            var speed=1f+extra.VelocityBonusPercent/100f;
            var damage=1f+extra.DamageBonusPercent/100f;
            if(!ImpulseRules.ValidBalance(extra.Cost,speed,damage)
                ||!Affordable(character.GetFloat(SorceryZdoKeys.Concentration.Current,0),baseCost,extra.Cost))return;
            lease.ImpulseCost=extra.Cost;lease.ImpulseSpeed=speed;lease.ImpulseDamage=damage;
        }
        // Called exactly once after the server transitions Launching -> Launched.
        // No arbitrary speed/damage/cost arrives from the owner.
        internal static void Confirm(TelekinesisLease lease,bool applied)
        {
            if(!applied||lease.ImpulseCost<=0){lease.ClearImpulse();return;}
            lease.ThrowDamage=ImpulseRules.DirectDamage(lease.ThrowDamage,lease.ImpulseDamage);
        }
    }
}
