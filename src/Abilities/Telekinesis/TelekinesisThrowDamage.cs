using System;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Shared by ordinary throws, Quick Throw and server-authorized near contacts.
    // Native item damage already includes quality/world level, never player weapon skill.
    internal static class TelekinesisThrowDamage
    {
        internal static bool Ammo(ItemDrop.ItemData item)=>item!=null && (item.m_shared.m_itemType==ItemDrop.ItemData.ItemType.Ammo
            ||item.m_shared.m_itemType==ItemDrop.ItemData.ItemType.AmmoNonEquipable);
        internal static bool Consumable(ItemDrop.ItemData item)=>item!=null && !item.m_shared.m_useDurability
            &&(Ammo(item)||!InventoryQuickThrowRules.Equipment(item));
        internal static HitData.DamageTypes Calculate(ItemDrop.ItemData item,float bodyMass,bool quick,int level,TelekinesisConfig config)
        {
            var damage=item!=null?item.GetDamage():default;
            if(!Valid(damage))throw new InvalidOperationException("Invalid native item damage.");
            if(item!=null && (Ammo(item)||item.IsWeapon()) && damage.GetTotalDamage()>0)
            {
                if(Ammo(item))damage.Modify(config.AmmoDamageMultiplier.Value);
                else if(damage.GetTotalDamage()<config.WeaponMinimumDamage.Value)
                    damage.Modify(config.WeaponMinimumDamage.Value/damage.GetTotalDamage());
            }
            else damage=new HitData.DamageTypes{m_blunt=Physical(item!=null?item.GetWeight(1):bodyMass,
                config.MiscBaseDamage.Value,config.MiscMassDamageScale.Value,config.MiscMaximumDamage.Value)};
            if(quick)damage.Modify(QuickMultiplier(level,config.QuickDamageMultiplier.Value));
            return Valid(damage)?damage:throw new InvalidOperationException("Invalid throw damage result.");
        }
        internal static float Physical(float unitMass,float minimum=5,float scale=3,float cap=35)=>
            TelekinesisBalance.Finite(unitMass)&&unitMass>=0?(float)Math.Min(cap,minimum+scale*Math.Sqrt(Math.Min(unitMass,1000000))):0;
        internal static float QuickMultiplier(int level,float multiplier=1.25f)=>multiplier; // Retired power level has no damage effect.
        internal static HitData.DamageTypes Contact(HitData.DamageTypes damage,float normalSpeed,float minimumSpeed)=>
            TelekinesisBalance.Finite(normalSpeed)&&normalSpeed>=minimumSpeed&&Valid(damage)?damage:default;
        private static bool Component(float value)=>TelekinesisBalance.Finite(value)&&value>=0&&value<=1000000;
        internal static bool Valid(HitData.DamageTypes d)=>Component(d.m_damage)&&Component(d.m_blunt)&&Component(d.m_slash)
            &&Component(d.m_pierce)&&Component(d.m_chop)&&Component(d.m_pickaxe)&&Component(d.m_fire)&&Component(d.m_frost)
            &&Component(d.m_lightning)&&Component(d.m_poison)&&Component(d.m_spirit)&&Component(d.m_nonPlayer)
            &&TelekinesisBalance.Finite(d.GetTotalDamage());
        // DamageTypes has no standalone native package serializer in this game build.
        internal static void Write(ZPackage p,HitData.DamageTypes d)
        {
            p.Write(d.m_damage);p.Write(d.m_blunt);p.Write(d.m_slash);p.Write(d.m_pierce);p.Write(d.m_chop);p.Write(d.m_pickaxe);
            p.Write(d.m_fire);p.Write(d.m_frost);p.Write(d.m_lightning);p.Write(d.m_poison);p.Write(d.m_spirit);p.Write(d.m_nonPlayer);
        }
        internal static HitData.DamageTypes Read(ZPackage p)=>new HitData.DamageTypes
        {
            m_damage=p.ReadSingle(),m_blunt=p.ReadSingle(),m_slash=p.ReadSingle(),m_pierce=p.ReadSingle(),m_chop=p.ReadSingle(),m_pickaxe=p.ReadSingle(),
            m_fire=p.ReadSingle(),m_frost=p.ReadSingle(),m_lightning=p.ReadSingle(),m_poison=p.ReadSingle(),m_spirit=p.ReadSingle(),m_nonPlayer=p.ReadSingle()
        };
    }
}
