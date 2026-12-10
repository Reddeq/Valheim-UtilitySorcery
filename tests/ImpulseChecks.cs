using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

internal static class ImpulseChecks
{
    private static readonly Assembly Mod = typeof(ImpulseRules).Assembly;
    internal static void Run(Action<bool, string> check)
    {
        TelekineticThrows(check);
        float carry=0f;
        var spacing=ReddeqsUtilitySorcery.Effects.ImpulseVfx.TrailSpacing;
        int Samples(float distance)=>ReddeqsUtilitySorcery.Effects.ImpulseVfx.TrailSamples(distance,ref carry,out _);
        check(Samples(0)==0&&Samples(spacing*0.5f)==0&&Samples(spacing*0.5f)==1,
            "Impulse trail: stationary frames emit nothing and fractional travel accumulates");
        carry=0f;var fine=0;
        for(var i=0;i<20;i++)fine+=Samples(spacing*0.25f);
        carry=0f;var coarse=Samples(spacing*5f);
        check(fine==5&&coarse==5,"Impulse trail: density independent of frame subdivision");
        check(Samples(100f)==6,"Impulse trail: long frames have bounded emission");
        check(Samples(float.NaN)==0&&carry==0f,"Impulse trail: nonfinite movement resets safely");
        var data = new PlayerSorceryData { version = 3 };
        check(!ImpulseRules.Available(null) && !ImpulseRules.Available(data), "Impulse: no progression/awakening fails safely");
        SorceryProgression.Initiate(data);
        SorceryProgression.Learn(data, AbilityIds.Telekinesis);
        SorceryProgression.Assign(data, 1, AbilityIds.Telekinesis);
        SorceryProgression.LearnModifier(data, AbilityIds.Telekinesis, ModifierIds.Impulse);
        SorceryProgression.SetParameter(data, AbilityIds.Telekinesis, ModifierIds.Impulse, true);
        check(!ImpulseRules.Available(data), "Impulse: debug initiation and learned modifier cannot bypass first awakening");
        SorceryProgression.FirstAwakening(data);
        check(ImpulseRules.Available(data), "Impulse: awakened learned assigned enabled modifier is available");
        var copy = SorceryDataCodec.Copy(data);
        copy.learnedAbilities.Clear();
        check(!ImpulseRules.Available(copy), "Impulse: learned Telekinesis is required even if stale slot/modifier remains");
        copy = SorceryDataCodec.Copy(data); copy.slots.Clear();
        check(!ImpulseRules.Available(copy), "Impulse: learned Telekinesis must occupy a slot");
        copy = SorceryDataCodec.Copy(data); copy.learnedModifiers.Clear();
        check(!ImpulseRules.Available(copy), "Impulse: enabled parameter cannot bypass modifier learning");
        copy = SorceryDataCodec.Copy(data);
        SorceryProgression.SetParameter(copy, AbilityIds.Telekinesis, ModifierIds.Impulse, false);
        check(!ImpulseRules.Available(copy) && !ImpulseRules.Available(SorceryDataCodec.Copy(copy)), "Impulse: OFF remains OFF after real codec roundtrip");
        SorceryProgression.Learn(data, AbilityIds.Shift);
        SorceryProgression.AddSlot(data);
        SorceryProgression.Assign(data, 2, AbilityIds.Shift); data.activeSlot = 2;
        SorceryProgression.SetMarkVisible(data, false);
        check(ImpulseRules.Available(data) && SorceryProgression.Selected(data) == AbilityIds.Shift,
            "Impulse: selected Shift and hidden permanent Mark do not disable passive Telekinesis");
        var restored = SorceryDataCodec.Deserialize(SorceryDataCodec.Serialize(data), out var repaired);
        check(!repaired && ImpulseRules.Available(restored) && !SorceryProgression.IsMarkVisible(restored),
            "Impulse: learning, activation and hidden Mark survive per-character persistence");
        check(!ImpulseRules.Available(new PlayerSorceryData { version = 3 }), "Impulse: another character inherits no activation");

        Payment(check);
        Classification(check);
        Damage(check);
        PackagingAndConfig(check);
        NativeIntegration(check);
    }

    private static void Payment(Action<bool, string> check)
    {
        float concentration = 10; var paid = 0; var applied = 0; var rollbacks = 0;
        var shot = new ImpulsePayment();
        bool Cast(ImpulsePayment receipt, float cost = 10) => receipt.TryApply(cost,
            () => concentration, amount => { concentration -= amount; paid++; }, amount => concentration += amount,
            () => applied++, () => rollbacks++);
        check(Cast(shot) && concentration == 0 && paid == 1 && applied == 1 && shot.Applied,
            "Impulse: exact 10 Concentration pays once and applies exactly once");
        check(!Cast(shot) && paid == 1 && applied == 1, "Impulse: repeated Setup/observer callbacks cannot pay or multiply twice");
        concentration = 9.99f;
        check(!Cast(new ImpulsePayment()) && concentration == 9.99f && applied == 1 && rollbacks == 0,
            "Impulse: insufficient Concentration leaves resource and projectile untouched");
        concentration = 20;
        check(Cast(new ImpulsePayment(), 20) && concentration == 0, "Impulse: final cost is debited exactly once");
        concentration = 100;
        check(Cast(new ImpulsePayment(), 0.1f) && concentration == 100f - 0.1f,
            "Impulse: valid fractional payment survives native float subtraction rounding");
        concentration = 0; var beforePaid = paid;
        check(Cast(new ImpulsePayment(), 0) && paid == beforePaid && concentration == 0, "Impulse: zero cost works at zero Concentration without UseEitr");
        check(Cast(new ImpulsePayment(), 0) && paid == beforePaid, "Impulse: zero final cost does not debit resource");
        concentration = 25; var enhanced = 0;
        for (var i = 0; i < 5; i++) if (Cast(new ImpulsePayment())) enhanced++;
        check(enhanced == 2 && concentration == 5, "Impulse: a five-projectile burst pays independently and enhances only affordable shots");
        concentration = 50;
        for (var i = 0; i < 5; i++) Cast(new ImpulsePayment());
        check(concentration == 0, "Impulse: five enhanced projectiles cost exactly fifty Concentration");
        concentration = 20; var changed = false;
        var failed = new ImpulsePayment();
        try
        {
            failed.TryApply(10, () => concentration, amount => concentration -= amount, amount => concentration += amount,
                () => { changed = true; throw new InvalidOperationException("test apply failure"); }, () => changed = false);
            check(false, "Impulse: apply exception must propagate to the logged weapon boundary");
        }
        catch (InvalidOperationException) { check(concentration == 20 && !changed && !failed.Applied, "Impulse: failed application rolls back mutation and measured Concentration"); }
        check(!new ImpulsePayment().TryApply(10, () => concentration, _ => { }, amount => concentration += amount,
            () => changed = true, () => changed = false) && concentration == 20 && !changed,
            "Impulse: cancelled native debit cannot grant a free enhancement or duplicate a refund");
        check(!new ImpulsePayment().TryApply(10, () => concentration, amount => concentration -= 3, amount => concentration += amount,
            () => changed = true, () => changed = false) && concentration == 20 && !changed,
            "Impulse: partial payment refunds only the actual debit");
        try
        {
            new ImpulsePayment().TryApply(10, () => concentration, amount => { concentration -= 4; throw new InvalidOperationException(); },
                amount => concentration += amount, () => changed = true, () => changed = false);
        }
        catch (InvalidOperationException) { check(concentration == 20 && !changed, "Impulse: exception after partial native debit refunds measured amount"); }
        var reentrant = new ImpulsePayment(); var nested = true;
        check(reentrant.TryApply(10, () => concentration, amount => concentration -= amount, amount => concentration += amount,
            () => nested = Cast(reentrant), () => { }) && !nested && concentration == 10,
            "Impulse: reentrant callbacks on the same shot cannot double debit");
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f })
        {
            check(!ImpulseRules.CanPay(100, invalid), "Impulse: invalid final cost rejected: " + invalid);
            check(!ImpulseRules.ValidBalance(10, invalid, 1.5f) && !ImpulseRules.ValidBalance(invalid, 1.75f, 1.5f)
                && !ImpulseRules.ValidBalance(10, 1.75f, invalid), "Impulse: invalid balance rejected: " + invalid);
        }
        check(ImpulseRules.ValidBalance(0, 0, 0) && !ImpulseRules.CanPay(100, float.PositiveInfinity), "Impulse: zero multipliers allowed and cost overflow rejected");
        var original = new Vector3(12, 3, -4);
        var velocity = ImpulseRules.LaunchVelocity(original, 1.75f);
        check(velocity.x == 21 && velocity.y == 5.25f && velocity.z == -7, "Impulse: final native velocity scales all components including vertical spread");
    }

    private static void Classification(Action<bool, string> check)
    {
        ImpulseRejection Source(ProjectileType category = ProjectileType.Physical, Skills.SkillType skill = Skills.SkillType.Axes,
            Attack.AttackType attack = Attack.AttackType.Projectile, bool direct = true, bool owner = true, bool area = false, float concentration = 0) =>
            ImpulseRules.Classify(direct, owner, attack, skill, skill, concentration, category, area);
        foreach (var category in new[] { ProjectileType.Arrow, ProjectileType.Bolt, ProjectileType.Spear, ProjectileType.Harpoon, ProjectileType.None, ProjectileType.Physical })
            check(Source(category) == ImpulseRejection.None, "Impulse: confirmed physical weapon category accepted without prefab names: " + category);
        check(Source(skill: Skills.SkillType.Axes, attack: Attack.AttackType.TriggerProjectile) == ImpulseRejection.None
            && Source(skill: Skills.SkillType.Knives) == ImpulseRejection.None, "Impulse: mod-style axe/knife skills and secondary projectile attacks are eligible by context");
        check(Source(ProjectileType.Physical | ProjectileType.Arrow) == ImpulseRejection.None
            && Source(ProjectileType.Physical | ProjectileType.Magic) == ImpulseRejection.UnsupportedCategory,
            "Impulse: physical flags combine safely but mixed magic flags are rejected");
        check(Source(owner: false) == ImpulseRejection.NotPlayerOwned, "Impulse: creature/foreign owner is rejected");
        check(Source(direct: false) == ImpulseRejection.UnconfirmedSource, "Impulse: turret, secondary spawn, VFX and Telekinesis throws lack direct weapon provenance");
        check(Source(attack: Attack.AttackType.Horizontal) == ImpulseRejection.UnconfirmedSource, "Impulse: ordinary melee attacks do not qualify");
        check(Source(skill: Skills.SkillType.ElementalMagic) == ImpulseRejection.Magic
            && Source(skill: Skills.SkillType.BloodMagic) == ImpulseRejection.Magic
            && Source(concentration: 1) == ImpulseRejection.Magic, "Impulse: staff/magic skills and Concentration attacks are excluded");
        check(ImpulseRules.Classify(true, true, Attack.AttackType.Projectile, Skills.SkillType.Bows, Skills.SkillType.ElementalMagic,
            0, ProjectileType.Arrow, false) == ImpulseRejection.Magic, "Impulse: magical hit metadata also vetoes a physical-looking weapon");
        foreach (var category in new[] { ProjectileType.Magic, ProjectileType.Bomb, ProjectileType.AOE, ProjectileType.Fire, ProjectileType.Summon, (ProjectileType)999 })
            check(Source(category) == ImpulseRejection.UnsupportedCategory, "Impulse: spell/explosive/unknown category left unchanged: " + category);
        check(Source(area: true) == ImpulseRejection.AreaEffect, "Impulse: area or continuous damage is never multiplied as a direct hit");
    }

    private static void Damage(Action<bool, string> check)
    {
        var original = new HitData.DamageTypes { m_damage = 2, m_blunt = 4, m_slash = 6, m_pierce = 8, m_chop = 10,
            m_pickaxe = 12, m_frost = 14, m_lightning = 16, m_poison = 18, m_fire = 20, m_spirit = 22, m_nonPlayer = 3 };
        var enhanced = ImpulseRules.DirectDamage(original, 1.5f);
        check(enhanced.m_damage == 3 && enhanced.m_blunt == 6 && enhanced.m_slash == 9 && enhanced.m_pierce == 12
            && enhanced.m_chop == 15 && enhanced.m_pickaxe == 18 && enhanced.m_frost == 21 && enhanced.m_lightning == 24,
            "Impulse: all eight immediate damage channels scale exactly 1.5x");
        check(enhanced.m_poison == 18 && enhanced.m_fire == 20 && enhanced.m_spirit == 22 && enhanced.m_nonPlayer == 3,
            "Impulse: native DoT payloads and nonPlayer metadata remain unchanged");
        check(original.m_pierce == 8 && original.m_fire == 20, "Impulse: source damage struct is never mutated");
        check(ImpulseRules.DirectDamage(original, 0).m_pierce == 0 && ImpulseRules.DirectDamage(original, 0).m_fire == 20,
            "Impulse: zero direct multiplier still preserves native burn payload");
        original.m_pierce = float.MaxValue;
        check(!ImpulseRules.FiniteDamage(ImpulseRules.DirectDamage(original, 10)), "Impulse: damage overflow is detected before payment");
    }

    private static void PackagingAndConfig(Action<bool, string> check)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
        if (root == null) throw new InvalidOperationException("Repository root missing.");
        var config = new ConfigFile(Path.Combine(root.FullName, ".tools", "impulse-check.cfg"), false) { SaveOnConfigSet = false };
        var tuning = new ReddeqsUtilitySorcery.Abilities.Telekinesis.ImpulseConfig(config);
        check(tuning.SkillGain.Value == 1f && tuning.UnlockCost.Value == 5
            && tuning.Enabled.Value && !tuning.DebugLogging.Value,
            "Impulse: authored defaults preserve XP, learning and availability");
        check(!config.Keys.Any(key => key.Section == "Impulse"), "Impulse: internal tuning is not registered in the CFG");
        var ability = (IUtilityAbility)Activator.CreateInstance(Mod.GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.TelekinesisAbility", true),
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, new object[] { null }, null);
        check(ability.Definition.Parameters.Count(p => p.Id == ModifierIds.Impulse) == 1, "Impulse: actual Telekinesis definition exposes its modifier to trance");
        const string relative = "modifiers/telekinesis/impulse.png";
        const string resource = "ReddeqsUtilitySorcery.Trance.modifiers.telekinesis.impulse.png";
        var folder = Path.Combine(root.FullName, "assets", "ui", "trance");
        var png = File.ReadAllBytes(Path.Combine(folder, relative));
        var loader = Mod.GetType("ReddeqsUtilitySorcery.UI.TranceAssetRegistry", true).GetMethod("ReadAssetBytes", BindingFlags.NonPublic | BindingFlags.Static);
        byte[] Load(string path) => (byte[])loader.Invoke(null, new object[] { path, relative, resource });
        check(Load(folder).SequenceEqual(png), "Impulse: actual asset loader reads external icon bytes");
        check(Load(Path.Combine(root.FullName, ".tools", "missing-impulse-assets")).SequenceEqual(png), "Impulse: actual asset loader falls back to the correct embedded icon");
        check(png[0] == 137 && png[1] == 80 && png[19] == 128 && png[23] == 128 && png[24] == 8 && png[25] == 6,
            "Impulse: shipped icon is a 128x128 eight-bit RGBA PNG");
    }

    private static void NativeIntegration(Action<bool, string> check)
    {
        using var native = ModuleDefinition.ReadModule(typeof(Player).Assembly.Location);
        var fire = native.Types.Single(type => type.Name == "Attack").Methods.Single(method => method.Name == "FireProjectileBurst");
        check(fire.Body.Instructions.Count(i => i.Operand is MethodReference m && m.DeclaringType.Name == "IProjectile" && m.Name == "Setup") == 1,
            "Impulse: actual installed Valheim IL has precisely one direct weapon Setup integration point");
        var setup = native.Types.Single(type => type.Name == "Projectile").Methods.Single(method => method.Name == "Setup");
        check(setup.Parameters.Count == 6 && setup.Parameters[1].Name == "velocity" && setup.Parameters[3].Name == "hitData"
            && setup.Parameters[4].Name == "item" && setup.Parameters[5].Name == "ammo", "Impulse: verified native Setup signature has owner/velocity/hit/weapon/ammo");
        check(setup.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_originalHitData")
            && setup.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_vel"), "Impulse: real Setup stores original HitData and native launch velocity");
        var transpiler = Mod.GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.WeaponProjectileLaunch", true)
            .GetMethod("Transpiler", BindingFlags.Static | BindingFlags.NonPublic);
        var call = new CodeInstruction(OpCodes.Callvirt, typeof(IProjectile).GetMethod("Setup"));
        var output = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null, new object[] { new[] { call } })).ToArray();
        check(output.Length == 2 && output[0].opcode == OpCodes.Ldarg_0 && output[1].opcode == OpCodes.Call
            && ((MethodInfo)output[1].operand).Name == "SetupWeaponProjectile", "Impulse: actual Harmony transpiler routes only the native Setup call with its Attack context");
        foreach (var count in new[] { 0, 2 })
        {
            try
            {
                ((IEnumerable<CodeInstruction>)transpiler.Invoke(null, new object[] { Enumerable.Range(0, count)
                    .Select(_ => new CodeInstruction(OpCodes.Callvirt, typeof(IProjectile).GetMethod("Setup"))).ToArray() })).ToArray();
                check(false, "Impulse: changed native launch shape must fail explicitly");
            }
            catch (InvalidOperationException) { check(true, "Impulse: unexpected native Setup count rejected explicitly: " + count); }
        }
        using var module = ModuleDefinition.ReadModule(Mod.Location);
        foreach (var name in new[] { "WeaponProjectileLaunch", "ImpulseRepeatSetup", "ImpulseReplicaCreated" })
            check(!module.Types.Single(type => type.Name == name).CustomAttributes.Any(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch"),
                "Impulse: optional hook cannot be discovered by assembly PatchAll: " + name);
        var installer = module.Types.Single(type => type.Name == "ImpulsePatchInstaller").Methods.Single(m => m.Name == "Install");
        check(installer.Body.ExceptionHandlers.Any(h => h.CatchType?.FullName == "System.Exception")
            && installer.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "UnpatchSelf")
            && installer.Body.Instructions.Any(i => i.Operand is string text && text.EndsWith(".impulse", StringComparison.Ordinal)),
            "Impulse: optional installer catches failure and rolls back its separate Harmony owner");
        var service = module.Types.Single(type => type.Name == "ImpulseService");
        var methods = service.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>();
        check(!methods.Any(m => m.Name is "Damage" or "RaiseSkill") && methods.Count(m => m.Name == "AddExperience") == 1, "Impulse: production service awards Telekinesis XP without a second damage call");
        check(service.Methods.Single(m => m.Name == "TryEnhance").Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "IsLocalOwner"),
            "Impulse: production payment path includes local character ownership gate");
    }
    private static void TelekineticThrows(Action<bool,string> check)
    {
        foreach(var quick in new[]{false,true})
        {
            var cost=AbilityBalance.Calculate(AbilityIds.Telekinesis,quick?ModifierIds.QuickThrow:null,0,0).Cost;
            var bonus=AbilityBalance.Calculate(AbilityIds.Telekinesis,ModifierIds.Impulse,0,0);
            check(TelekinesisThrowImpulse.Affordable(cost+bonus.Cost,cost,bonus.Cost)
                && !TelekinesisThrowImpulse.Affordable(cost+bonus.Cost-0.01f,cost,bonus.Cost)
                && !TelekinesisThrowImpulse.Affordable(cost,cost,bonus.Cost),
                "Impulse throw: exact combined cost enhances; base-only resource keeps normal throw "+quick);
            var l=new TelekinesisLease{Quick=quick,QuickSpeed=45,ImpulseCost=bonus.Cost,
                ImpulseSpeed=1+bonus.VelocityBonusPercent/100,ImpulseDamage=1+bonus.DamageBonusPercent/100,
                ThrowDamage=new HitData.DamageTypes{m_blunt=20,m_pierce=40,m_fire=10}};
            check(Math.Abs(l.EffectiveQuickSpeed-63f)<0.001f,"Impulse throw: quick motion envelope scales with authorized speed");
            TelekinesisThrowImpulse.Confirm(l,true);
            check(l.ThrowDamage.m_blunt==25&&l.ThrowDamage.m_pierce==50&&l.ThrowDamage.m_fire==10,
                "Impulse throw: server scales immediate damage only "+quick);
            l=new TelekinesisLease{Quick=quick,QuickSpeed=45,ImpulseCost=8,ImpulseSpeed=1.4f,ImpulseDamage=1.25f,
                ThrowDamage=new HitData.DamageTypes{m_blunt=20}};
            TelekinesisThrowImpulse.Confirm(l,false);
            check(l.ImpulseCost==0&&l.ImpulseSpeed==1&&l.EffectiveQuickSpeed==45&&l.ThrowDamage.m_blunt==20,
                "Impulse throw: declining authorized bonus restores base speed and damage "+quick);
            TelekinesisThrowImpulse.Confirm(l,true);
            check(l.ThrowDamage.m_blunt==20,"Impulse throw: no bonus without authorization");
        }
        check(!TelekinesisThrowImpulse.Affordable(float.NaN,7,8)
            && !TelekinesisThrowImpulse.Affordable(20,7,float.PositiveInfinity)
            && !TelekinesisThrowImpulse.Affordable(20,7,0),
            "Impulse throw: invalid extra cost or resource never enables enhancement");
        using var module=ModuleDefinition.ReadModule(Mod.Location);
        MethodDefinition Method(string type,string name)=>module.Types.Single(t=>t.Name==type).Methods.Single(m=>m.Name==name);
        bool Calls(MethodDefinition method,string type,string name)=>method.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name==type&&m.Name==name);
        var launch=Method("TelekinesisThrowController","Launch");
        check(launch.Body.Instructions.Count(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="ConcentrationService"&&m.Name=="TrySpend")==1
            &&Calls(launch,"ConcentrationService","Refund")&&Calls(launch,"TelekinesisLease","SpeedLimit"),
            "Impulse throw: common launch has one combined debit, rollback and authorized speed cap");
        check(Calls(Method("TelekinesisSession","FixedTick"),"TelekinesisThrowController","Launch")
            &&Calls(Method("QuickThrowSession","FixedTick"),"TelekinesisThrowController","Launch"),
            "Impulse throw: both physical routes share the enhanced launch");
        check(Calls(Method("TelekinesisNetworkManager","Launch"),"TelekinesisThrowImpulse","Wants")
            &&Calls(Method("TelekinesisServer","TryQuickLaunch"),"TelekinesisThrowImpulse","Authorize")
            &&Calls(Method("TelekinesisThrowImpulse","Confirm"),"ImpulseRules","DirectDamage"),
            "Impulse throw: request is only preference; server authorizes and computes damage");
    }

}
