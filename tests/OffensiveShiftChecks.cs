using System;
using UnityEngine;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Progression;

internal static class OffensiveShiftChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var small = new Vector3(0.5f, 1, 0.5f);
        var troll = new Vector3(1.5f, 3, 2);
        var normal = OffensiveShiftRules.BehindPoint(Vector3.zero, small, Vector3.forward, 1.5f, 0);
        var large = OffensiveShiftRules.BehindPoint(Vector3.zero, troll, Vector3.forward, 1.5f, 0);
        check(normal == new Vector3(0, 0, -2), "offensive landing is 1.5 m beyond rear boundary, not centre");
        check(large == new Vector3(0, 0, -3.5f), "large character extents move the landing farther behind its body");
        check(OffensiveShiftRules.BehindPoint(new Vector3(10, 5, 10), troll, Vector3.right, 1.5f, 2) == new Vector3(7, 2, 10),
            "target facing and feet height determine behind position independently of caster position");
        var diagonal = new Vector3(1, 0, 1).normalized;
        check(Math.Abs(OffensiveShiftRules.RearExtent(troll, diagonal) - 3.5f / (float)Math.Sqrt(2)) < 0.00001f,
            "diagonal facing uses projected combined bounds, not a fixed creature radius");
        check(OffensiveShiftRules.BehindBoundary(normal, Vector3.zero, small, Vector3.forward, 1.5f)
            && OffensiveShiftRules.BehindBoundary(normal + Vector3.right * 0.75f, Vector3.zero, small, Vector3.forward, 1.5f),
            "small lateral search remains behind the same rear boundary");
        check(!OffensiveShiftRules.BehindBoundary(new Vector3(0, 0, -1), Vector3.zero, small, Vector3.forward, 1.5f),
            "a point inside the required rear separation is rejected");
        check(!OffensiveShiftRules.InRange(Vector3.zero, new Vector3(0, 0, 11), Vector3.forward, 10),
            "large target cannot bypass target range using its near collider face");
        check(!OffensiveShiftRules.InRange(Vector3.zero, Vector3.forward * 9, Vector3.forward * 11, 10),
            "in-range target cannot permit an out-of-range rear landing");
        check(OffensiveShiftRules.InRange(Vector3.zero, Vector3.forward * 10, Vector3.right * 10, 10),
            "both exact range boundaries are accepted");
        var data = new PlayerSorceryData { version = 3 };
        SorceryProgression.FirstAwakening(data);
        check(!SorceryProgression.LearnModifier(data, "shift", "offensiveShift"), "offensive learning requires the base ability");
        SorceryProgression.Learn(data, "shift");
        SorceryProgression.Assign(data, 1, "shift");
        foreach (var id in new[] { "airShift", "activeDefensiveShift", "passiveDefensiveShift", "offensiveShift" })
        { SorceryProgression.LearnModifier(data, "shift", id); SorceryProgression.SetParameter(data, "shift", id, true); }
        var loaded = SorceryDataCodec.Copy(data);
        check(SorceryProgression.Parameter(loaded, "shift", "offensiveShift") && loaded.slots.Count == 1,
            "offensive learned/enabled state survives native production JSON without granting slots");
        check(!SorceryProgression.LearnModifier(loaded, "shift", "offensiveShift"), "offensive modifier cannot be learned twice");
        SorceryProgression.RevokeModifier(loaded, "shift", "offensiveShift");
        check(!SorceryProgression.Parameter(loaded, "shift", "offensiveShift")
            && SorceryProgression.Parameter(loaded, "shift", "airShift")
            && SorceryProgression.Parameter(loaded, "shift", "activeDefensiveShift")
            && SorceryProgression.Parameter(loaded, "shift", "passiveDefensiveShift"),
            "revoking offensive upgrade preserves all pre-existing Shift modifiers");
        var old = new PlayerSorceryData { version = 3 };
        SorceryProgression.FirstAwakening(old); SorceryProgression.Learn(old, "shift");
        check(!SorceryProgression.ModifierLearned(SorceryDataCodec.Copy(old), "shift", "offensiveShift"),
            "old character saves do not receive a free offensive unlock");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance;
        check(typeof(Character).GetField("m_eye", flags)?.FieldType == typeof(Transform)
            && typeof(Player).GetMethod("UpdateEyeRotation", flags) != null, "native eye access used by scoped camera easing exists");
        check(typeof(GameCamera).GetMethod("GetCameraPosition", flags)?.GetParameters().Length == 3,
            "narrow camera pose hook matches installed native method");
        var configFile = new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "OffensiveBuff-" + Guid.NewGuid().ToString("N") + ".cfg"), false) { SaveOnConfigSet = false };
        var balance = new OffensiveShiftConfig(configFile);
        check(balance.BuffDuration.Value == 3 && balance.Bonus(0) == 1 && balance.Bonus(50) == 1
            && balance.Bonus(100) == 1 && balance.Bonus(-1) == 1 && balance.Bonus(101) == 1,
            "offensive buff power one: three seconds and one percent independent of native skill");
        balance.DamageBonusAtSkill100.Value = 40;
        check(balance.Bonus(50) == 1, "legacy offensive skill endpoints cannot reintroduce damage bonuses");
        foreach (var skill in new[] { global::Skills.SkillType.Swords, global::Skills.SkillType.Knives,
            global::Skills.SkillType.Clubs, global::Skills.SkillType.Polearms, global::Skills.SkillType.Spears,
            global::Skills.SkillType.Axes, global::Skills.SkillType.Pickaxes, global::Skills.SkillType.Unarmed })
        {
            foreach (var type in new[] { Attack.AttackType.Horizontal, Attack.AttackType.Vertical, Attack.AttackType.Area })
                check(OffensiveShiftRules.Melee(type, skill), "offensive buff admits melee swing " + skill + "/" + type);
            check(!OffensiveShiftRules.Melee(Attack.AttackType.Projectile, skill)
                && !OffensiveShiftRules.Melee(Attack.AttackType.TriggerProjectile, skill),
                "offensive buff excludes thrown weapons and projectiles: " + skill);
        }
        foreach (var skill in new[] { global::Skills.SkillType.Bows, global::Skills.SkillType.Crossbows,
            global::Skills.SkillType.ElementalMagic, global::Skills.SkillType.BloodMagic, global::Skills.SkillType.None })
            check(!OffensiveShiftRules.Melee(Attack.AttackType.Area, skill), "offensive buff excludes non-melee category " + skill);
        var targets = (System.Collections.Generic.IEnumerable<System.Reflection.MethodBase>)typeof(OffensiveShiftBuffHooks)
            .GetMethod("TargetMethods", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, null);
        var count = 0;
        foreach (var target in targets)
        { check(target != null && target.DeclaringType == typeof(Attack) && target.GetParameters().Length == 0,
            "offensive buff targets verified native attack execution methods"); count++; }
        check(count == 2, "offensive buff scopes only melee and area executions");
        // Attack constructor creates native AnimationCurve objects; only managed fields are
        // required to exercise the real finalizer outside the Unity process.
        var attack = (Attack)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Attack));
        attack.m_damageMultiplier = 2.5f;
        var finalizer = typeof(OffensiveShiftBuffHooks).GetMethod("Finalizer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var failure = new InvalidOperationException("native attack failed");
        var restoredError = finalizer.Invoke(null, new object[] { attack,
            new OffensiveShiftBuffHooks.AttackState { Applied = true, Original = 2f }, failure });
        check(attack.m_damageMultiplier == 2f && ReferenceEquals(restoredError, failure),
            "offensive buff restores original damage multiplier after native exception without swallowing it");
        finalizer.Invoke(null, new object[] { attack, default(OffensiveShiftBuffHooks.AttackState), null });
        check(attack.m_damageMultiplier == 2f, "unbuffed attacks retain their original damage multiplier");
    }
}
