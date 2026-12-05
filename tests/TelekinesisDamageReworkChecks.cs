using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;

internal static class TelekinesisDamageReworkChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var file=new ConfigFile(Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".cfg"),false) { SaveOnConfigSet=false };
        var config=new TelekinesisConfig(file);
        foreach(var entry in new[]{config.WeaponMinimumDamage,config.AmmoDamageMultiplier,config.MiscBaseDamage,
            config.MiscMassDamageScale,config.MiscMaximumDamage,config.QuickDamageMultiplier})
            check(!entry.Description.AcceptableValues.IsValid(float.NaN)&&!entry.Description.AcceptableValues.IsValid(float.PositiveInfinity),
                "Damage config: new balance parameter rejects nonfinite values "+entry.Definition.Key);
        var weapon=Item(ItemDrop.ItemData.ItemType.OneHandedWeapon,1,true);
        weapon.m_shared.m_damages=new HitData.DamageTypes{m_slash=20,m_fire=10};
        weapon.m_shared.m_damagesPerLevel=new HitData.DamageTypes{m_slash=5,m_fire=2};
        var damage=TelekinesisThrowDamage.Calculate(weapon,1000,false,100,config);
        check(Near(damage.m_slash,80f/3)&&Near(damage.m_fire,40f/3),"Damage rework: weak native weapon is floored proportionally to 40");
        weapon.m_quality=3;
        damage=TelekinesisThrowDamage.Calculate(weapon,1000,false,100,config);
        check(Near(damage.m_slash,30)&&Near(damage.m_fire,14),"Damage rework: native quality scaling retains individual types");
        foreach(var level in new[]{0,25,50,75,100})
        {
            var quick=TelekinesisThrowDamage.Calculate(weapon,1,true,level,config);
            check(Near(quick.GetTotalDamage(),44*config.QuickDamageMultiplier.Value),"Damage rework: Quick multiplier level "+level);
            var balance=AbilityBalance.Calculate(AbilityIds.Telekinesis,ModifierIds.QuickThrow,level,0);
            check(Near(balance.ThrowSpeed,45),"Damage rework: approved Quick speed remains level "+level);
        }
        var ammo=Item(ItemDrop.ItemData.ItemType.Ammo,50,false);
        ammo.m_shared.m_damages=new HitData.DamageTypes{m_pierce=26,m_poison=52};
        damage=TelekinesisThrowDamage.Calculate(ammo,200,false,0,config);
        check(Near(damage.m_pierce,14.3f)&&Near(damage.m_poison,28.6f),"Damage rework: elemental ammo uses only native damage times .55");
        check(!InventoryQuickThrowRules.Equipment(ammo)&&TelekinesisThrowDamage.Consumable(ammo),"Damage rework: ammo is consumed and cannot enter equipment Recall");
        var stone=Item(ItemDrop.ItemData.ItemType.Material,50,false);stone.m_shared.m_weight=2;
        var one=TelekinesisThrowDamage.Calculate(stone,2,false,0,config);
        var stack=TelekinesisThrowDamage.Calculate(stone,100,false,0,config);
        check(Near(one.m_blunt,5+3*(float)Math.Sqrt(2))&&Near(one.m_blunt,stack.m_blunt),"Damage rework: resource damage uses one unit, independent of stack body mass");
        var legacyKeys=new[]{"BaseDamageMultiplier","DamageMassExponent","MaximumImpactDamage","EquipmentDurabilityMultiplier","DurabilityLossMinimumPercent","DurabilityLossMaximumPercent","DurabilityLossPercentPerDamage","StackLossMinimumFraction","StackLossMaximumFraction","StackLossReferenceDamage"};
        check(legacyKeys.All(key=>!file.ContainsKey(new ConfigDefinition(SorceryConfigSections.Telekinesis,key))),
            "Damage config: obsolete damage and launch expenditure settings are no longer registered");
        var oldText="[Telekinesis]\n"+string.Join("\n",legacyKeys.Select(key=>key+" = 0"));
        check(ConfigReloadValidation.Parse(oldText,file,_=>true).Count==0
            && TelekinesisThrowDamage.Calculate(stone,100,false,0,config).Equals(one),
            "Damage config: legacy keys are ignored and cannot alter the fixed launch formula");
        var shield=Item(ItemDrop.ItemData.ItemType.Shield,1,true);shield.m_shared.m_weight=5;
        check(Near(TelekinesisThrowDamage.Calculate(shield,100,false,0,config).m_blunt,5+3*(float)Math.Sqrt(5)),"Damage rework: non-offensive shield uses physical damage");
        check(TelekinesisThrowDamage.Physical(float.NaN)==0&&TelekinesisThrowDamage.Physical(-1)==0
            &&TelekinesisThrowDamage.Physical(float.MaxValue)==35,"Damage rework: malformed and extreme mass is bounded");
        check(TelekinesisThrowDamage.Calculate(null,100000,false,0,config).m_blunt==35,"Damage rework: non-item physical object damage is capped");
        foreach(var item in new[]{weapon,shield})
        {
            item.m_durability=50;item.m_customData["enchantment"]="keep";
            TelekinesisLaunchCost.Expected(item,out var count,out var durability,out var destroy);
            check(count==1&&durability==49&&!destroy&&item.m_durability==50,"Launch cost: expectation is read-only");
            check(!TelekinesisLaunchCost.Apply(item)&&item.m_durability==49&&item.m_customData["enchantment"]=="keep","Launch cost: exact item loses one durability and preserves custom data");
        }
        weapon.m_durability=.5f;
        check(!TelekinesisLaunchCost.Apply(weapon)&&weapon.m_durability==0,"Launch cost: repairable zero durability item survives");
        weapon.m_shared.m_destroyBroken=true;
        check(TelekinesisLaunchCost.Apply(weapon),"Launch cost: native destroyBroken flag is respected");
        check(!TelekinesisLaunchCost.Apply(stone)&&stone.m_stack==49,"Launch cost: ordinary stack loses exactly one unit");
        stone.m_stack=1;
        check(TelekinesisLaunchCost.Apply(stone)&&stone.m_stack==0,"Launch cost: exhausted singleton becomes a zero-count physical receipt");
        var indestructible=Item(ItemDrop.ItemData.ItemType.Shield,1,false);
        check(!TelekinesisLaunchCost.Apply(indestructible)&&indestructible.m_stack==1,"Launch cost: no-durability equipment is not automatically consumed");
        foreach(var value in new[]{1.01f,1.02f,25.43f,100.17f,500.99f})
        {
            var remaining=TelekinesisLaunchCost.RemainingDurability(value);
            check((int)(TelekinesisLaunchCost.ForNativeWrite(remaining)*100)==(int)Math.Round((double)value*100)-100,
                "Launch cost: native hundredth precision cannot add accidental wear at "+value);
        }
        var precise=true;
        for(var cents=100;cents<100000;cents++)
            precise&=(int)(TelekinesisLaunchCost.ForNativeWrite(TelekinesisLaunchCost.RemainingDurability(cents/100f))*100)==cents-100;
        check(precise,"Launch cost: native encoding preserves the one-unit decrement across 99900 hundredth values");
        var nativeReceipt=Item(ItemDrop.ItemData.ItemType.Material,0,false);
        nativeReceipt.m_quality=3;nativeReceipt.m_variant=2;nativeReceipt.m_durability=TelekinesisLaunchCost.ForNativeWrite(.01f);
        nativeReceipt.m_customData["original"]="preserved";
        var nativePacket=new ZPackage();nativeReceipt.Save(nativePacket);nativePacket.SetPos(0);
        var restored=Item(ItemDrop.ItemData.ItemType.Material,1,false);
        ItemDrop.ItemData.Load(nativePacket,restored,(global::Version.Item)110);
        check(restored.m_stack==0&&Near(restored.m_durability,.01f)&&restored.m_quality==3&&restored.m_variant==2
            &&restored.m_customData["original"]=="preserved","Native receipt: actual ItemData Save/Load retains zero count, wear, quality, variant and custom data");
        var book=new TelekinesisReservationBook();book.Reserve(1,"source","operation");book.Reserve(2,"busy","other");
        check(!book.Retarget("source","busy","operation")&&!book.Retarget("source","unit","old"),"World split: conflicting/foreign retarget leaves reservations intact");
        check(book.Retarget("source","unit","operation")&&!book.Retarget("source","second","operation")
            &&book.Reserve(3,"source","new")&&!book.Reserve(4,"unit","duplicate"),"World split: one atomic reservation transfer frees only the remainder");
        var components=typeof(HitData.DamageTypes).GetFields().Where(f=>f.FieldType==typeof(float)).ToArray();
        object all=new HitData.DamageTypes();
        for(var i=0;i<components.Length;i++)components[i].SetValue(all,(float)(i+1));
        var packet=new ZPackage();TelekinesisThrowDamage.Write(packet,(HitData.DamageTypes)all);packet.SetPos(0);
        object decoded=TelekinesisThrowDamage.Read(packet);
        check(components.Length==12&&components.All(f=>Equals(f.GetValue(all),f.GetValue(decoded))),"Damage wire: all twelve actual game damage components roundtrip without loss");
        check(!TelekinesisThrowDamage.Valid(new HitData.DamageTypes{m_fire=float.NaN})
            &&!TelekinesisThrowDamage.Valid(new HitData.DamageTypes{m_poison=-1}),"Damage wire: malformed and negative components cannot reach native damage");
        Inspect(check);
    }
    private static ItemDrop.ItemData Item(ItemDrop.ItemData.ItemType type,int stack,bool durability)=>new ItemDrop.ItemData
    {m_quality=1,m_stack=stack,m_shared=new ItemDrop.ItemData.SharedData{m_itemType=type,m_useDurability=durability,m_maxStackSize=50,m_destroyBroken=false}};
    private static bool Near(float a,float b)=>Math.Abs(a-b)<0.001f;
    private static void Inspect(Action<bool,string> check)
    {
        using var mod=ModuleDefinition.ReadModule(typeof(AbilityBalance).Assembly.Location);
        MethodDefinition Method(string type,string method)=>mod.Types.Single(t=>t.Name==type).Methods.Single(m=>m.Name==method);
        bool Calls(MethodDefinition m,string type,string name)=>m.Body.Instructions.Any(i=>i.Operand is MethodReference r&&r.DeclaringType.Name==type&&r.Name==name);
        var authorize=Method("TelekinesisServer","Authorize");
        check(!Calls(authorize,"TelekinesisThrowMath","Damage")&&Calls(authorize,"Dictionary`2","TryGetValue")
            &&Calls(authorize,"TelekinesisThrowDamage","Contact"),"Damage authority: contact speed is only a threshold and creature replay is checked");
        check(Calls(Method("TelekinesisServer","Grant"),"TelekinesisThrowDamage","Calculate")
            &&mod.Types.Single(t=>t.Name=="TelekinesisServer").NestedTypes.SelectMany(t=>t.Methods)
                .Any(m=>m.Name.Contains("SendDamage")&&Calls(m,"TelekinesisThrowDamage","Write"))
            &&Calls(Method("TelekinesisNetworkManager","ApplyDamage"),"TelekinesisThrowDamage","Read"),"Damage authority: server snapshots and transports all native damage components");
        check(Calls(Method("TelekinesisServer","TryChargeLaunch"),"ZDO","get_DataRevision")
            &&Calls(Method("TelekinesisServer","TryChargeLaunch"),"ZDO","GetVec3"),"Launch authority: request alone cannot charge without native motion evidence");
        check(Calls(Method("TelekinesisNetworkManager","ChargeLaunch"),"TelekinesisLaunchCost","Apply")
            &&Calls(Method("TelekinesisServer","CompleteLaunch"),"TelekinesisNetworkObject","Item")
            &&Method("TelekinesisServer","CompleteLaunch").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="LaunchDurability"),
            "Launch authority: owner applies fixed expenditure; server verifies native receipt");
        check(!Calls(Method("TelekinesisServer","Receipt"),"TelekinesisLaunchCost","Apply")
            &&!mod.Types.Single(t=>t.Name=="TelekinesisServer").Methods.Any(m=>m.Name=="Commit"),"Launch authority: misses and repeated collision receipts cannot add a second cost");
        check(!Method("TelekinesisServer","CompleteLaunch").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="InventoryImpactSettled")
            &&!InventoryQuickThrowRules.Resolved(true,false,false),"Recall authority: launch expenditure never substitutes for a missing authoritative impact receipt");
        check(Calls(Method("TelekinesisServer","CompleteSplit"),"TelekinesisReservationBook","Retarget")
            &&!Calls(Method("QuickThrowWorldSplit","Execute"),"TelekinesisNetworkObject","SetOwner"),"World split: only the child is transferred; original ownership is retained");
        check(Calls(Method("QuickThrowWorldSplit","Execute"),"InventoryQuickThrowExtraction","WorldShell")
            &&Calls(Method("InventoryQuickThrowExtraction","WorldShell"),"ItemDrop","DropItem"),"World split: supported native zero-shell factory is reused");
        var recovery=Method("InventoryQuickThrowFlight","Tick");
        check(Calls(recovery,"RecallTransfer","TryTransfer")
            &&Calls(recovery,"TelekinesisPermissions","Allowed")
            &&recovery.Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="ServerLaunched"),
            "Preparation recovery: real-object transfer requires negative launch result and unchanged ward boundaries");
        var cost=Method("TelekinesisNetworkManager","ChargeLaunch");
        check(cost.Body.Instructions.Any(i=>Equals(i.Operand,SorceryZdoKeys.Telekinesis.CommittedLease))
            &&Calls(cost,"TelekinesisLaunchCost","Save")&&Calls(Method("TelekinesisLaunchCost","Save"),"ItemDrop","SaveToZDO"),
            "Launch authority: persistent operation GUID and item data guard duplicate RPCs");
    }
}
