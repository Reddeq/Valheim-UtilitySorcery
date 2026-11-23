using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;

// Numeric fixture extracted from installed native item prefabs (bundle c4210710,
// 2026-11-14). No binary assets or replacement game implementations are shipped.
internal static class TelekinesisDamageBalanceChecks
{
    private sealed class NativeItem
    {
        public string Prefab {get;set;}
        public int Type {get;set;}
        public float Weight {get;set;}
        public Dictionary<string,float> Damage {get;set;}
        public Dictionary<string,float> PerLevel {get;set;}
        public bool UseDurability {get;set;}
        public float Draw {get;set;}
        public float Reload {get;set;}
    }
    internal static void Run(Action<bool,string> check)
    {
        using var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("TelekinesisThrowItems.json");
        var fixtures=JsonSerializer.Deserialize<NativeItem[]>(input);
        var config=new TelekinesisConfig(new ConfigFile(Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".cfg"),false));
        var table=new StringBuilder("| Native prefab, quality 1 | Ordinary | QT 0 | QT 25 | QT 50 | QT 75 | QT 100 |\n|---|---:|---:|---:|---:|---:|---:|\n");
        foreach(var fixture in fixtures)
        {
            var item=new ItemDrop.ItemData{m_quality=1,m_stack=50,m_shared=new ItemDrop.ItemData.SharedData
            {m_itemType=(ItemDrop.ItemData.ItemType)fixture.Type,m_weight=fixture.Weight,m_useDurability=fixture.UseDurability,
                m_damages=Damage(fixture.Damage),m_damagesPerLevel=Damage(fixture.PerLevel)}};
            var ordinary=TelekinesisThrowDamage.Calculate(item,999,false,0,config);
            table.Append("| "+fixture.Prefab+" | "+Number(ordinary.GetTotalDamage()));
            foreach(var level in new[]{0,25,50,75,100})
            {
                var damage=TelekinesisThrowDamage.Calculate(item,999,true,level,config);
                check(Near(damage.GetTotalDamage(),ordinary.GetTotalDamage()*config.QuickDamageMultiplier.Value),"Native balance: "+fixture.Prefab+" power "+level);
                foreach(var speed in new[]{2f,30,60,100,130})
                    check(TelekinesisThrowDamage.Contact(damage,speed,2).Equals(damage),"Native balance: speed "+speed+" leaves damage unchanged for "+fixture.Prefab+" power "+level);
                check(TelekinesisThrowDamage.Contact(damage,1.99f,2).GetTotalDamage()==0,"Native balance: subthreshold contact rejected for "+fixture.Prefab+" power "+level);
                table.Append(" | "+Number(damage.GetTotalDamage()));
            }
            table.AppendLine(" |");
            item.m_quality=3;
            var quality=TelekinesisThrowDamage.Calculate(item,999,false,0,config);
            check(quality.GetTotalDamage()>=ordinary.GetTotalDamage(),"Native balance: verified quality progression "+fixture.Prefab);
        }
        table.AppendLine("\n| Power | Multiplier | Speed m/s | Cost skill 0 | Cost skill 100 |\n|---|---:|---:|---:|---:|");
        foreach(var level in new[]{0,25,50,75,100})
        {
            var zero=AbilityBalance.Calculate(AbilityIds.Telekinesis,ModifierIds.QuickThrow,level,0);
            var max=AbilityBalance.Calculate(AbilityIds.Telekinesis,ModifierIds.QuickThrow,level,100);
            table.AppendLine($"| {level} | {Number(TelekinesisThrowDamage.QuickMultiplier(level))} | {Number(zero.ThrowSpeed)} | {Number(zero.Cost)} | {Number(max.Cost)} |");
        }
        table.AppendLine("\n| Launcher + ammo Q1 | Native skill | Mean vanilla hit | Draw/reload seconds | Vanilla DPS ceiling | QT level 0 hit / DPS ceiling | QT level 100 hit / DPS ceiling |\n|---|---:|---:|---:|---:|---:|---:|");
        foreach(var pair in new[]{("Bow","ArrowWood"),("BowFineWood","ArrowFire"),("BowDraugrFang","ArrowPoison"),("CrossbowArbalest","BoltIron")})
        {
            var launcher=fixtures.Single(f=>f.Prefab==pair.Item1);var ammo=fixtures.Single(f=>f.Prefab==pair.Item2);
            float Combat(Dictionary<string,float> d)=>d.Where(p=>p.Key!="m_chop"&&p.Key!="m_pickaxe"&&p.Key!="m_nonPlayer").Sum(p=>p.Value);
            foreach(var skill in new[]{0,100})
            {
                // Verified installed Skills.GetRandomSkillFactor, full draw;
                // animation/recovery time is intentionally not invented here.
                var center=.4f+.6f*skill/100;
                var mean=(Math.Max(0,center-.15f)+Math.Min(1,center+.15f))/2;
                var nativeHit=(Combat(launcher.Damage)+Combat(ammo.Damage))*mean;
                var interval=launcher.Draw>0?launcher.Draw*(1-.8f*skill/100):launcher.Reload*(1-.5f*skill/100);
                var quickZero=Combat(ammo.Damage)*.55f*1.25f;var quickMax=quickZero;
                table.AppendLine($"| {pair.Item1} + {pair.Item2} | {skill} | {Number(nativeHit)} | {Number(interval)} | {Number(nativeHit/interval)} | {Number(quickZero)} / {Number(quickZero/.88f)} | {Number(quickMax)} / {Number(quickMax/.88f)} |");
                check(interval>0&&nativeHit>0,"Native balance: vanilla cadence bound "+pair.Item1+" skill "+skill);
            }
        }
        var output=Path.Combine(".tools","telekinesis-damage-table.md");Directory.CreateDirectory(".tools");File.WriteAllText(output,table.ToString());
        check(fixtures.Length==19,"Native balance: all requested material, weapon, ammo and vanilla launcher fixtures present");
    }
    private static HitData.DamageTypes Damage(Dictionary<string,float> values)
    {
        object data=new HitData.DamageTypes();
        foreach(var pair in values)typeof(HitData.DamageTypes).GetField(pair.Key).SetValue(data,pair.Value);
        return (HitData.DamageTypes)data;
    }
    private static bool Near(float a,float b)=>Math.Abs(a-b)<.01f;
    private static string Number(float value)=>value.ToString("0.##",CultureInfo.InvariantCulture);
}
