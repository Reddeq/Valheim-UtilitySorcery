using System;
using UnityEngine;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Effects;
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
        check(balance.BuffDuration.Value == 3, "offensive buff lasts three seconds");
        check(balance.AimHoldSeconds.Value == 0.25f, "offensive aim begins after a quarter-second hold so a tap stays ordinary Shift");
        check(balance.AimAssistAngle.Value == 1.5f, "offensive aim assist defaults to a 1.5 degree cone");
        check(balance.AutoAttack.Value, "offensive rear teleport swings the equipped melee weapon by default");
        check(balance.AttackMagnetism.Value, "offensive attack magnetism keeps a moving target in reach by default");
        // Regression: the controller reads cost/cooldown/XP via `ability is IAbilityCastSettings`.
        // Dropping that interface from the class header silently zeroed all three (free Shift).
        check(typeof(ReddeqsUtilitySorcery.Abilities.IAbilityCastSettings).IsAssignableFrom(typeof(ShiftAbility)),
            "ShiftAbility implements IAbilityCastSettings so the controller spends concentration, cooldown and skill gain");
        // Aim-marker pulse + tremble: bounded, oscillating, deterministic pure math.
        check(OffensiveShiftPhantom.PulseIntensity(0f) == 1f, "phantom pulse starts at base intensity");
        float pulseMin = float.MaxValue, pulseMax = float.MinValue;
        for (int i = 0; i < 200; i++)
        {
            var p = OffensiveShiftPhantom.PulseIntensity(i * 0.02f);
            pulseMin = Mathf.Min(pulseMin, p); pulseMax = Mathf.Max(pulseMax, p);
        }
        check(pulseMin < 0.7f && pulseMax > 1.3f, "phantom pulse visibly oscillates brightness");
        var tremble = OffensiveShiftPhantom.TrembleOffset(1.234f);
        check(Mathf.Abs(tremble.x) <= 0.06f && Mathf.Abs(tremble.y) <= 0.06f && Mathf.Abs(tremble.z) <= 0.06f,
            "phantom tremble stays bounded per axis");
        check(OffensiveShiftPhantom.TrembleOffset(0.5f) != OffensiveShiftPhantom.TrembleOffset(0.51f),
            "phantom tremble moves over time");
        var euler = OffensiveShiftPhantom.TrembleEuler(0.5f);
        check(Mathf.Abs(euler.x) <= 2.1f && Mathf.Abs(euler.y) <= 2.1f && Mathf.Abs(euler.z) <= 2.1f,
            "phantom tremble rotation stays bounded per axis");
        check(euler != Vector3.zero, "phantom tremble includes a small rotational shake");
        // Auto-attack relies on the native player attack surface; guard it against the
        // installed assembly the same way the scoped camera hooks are guarded above.
        const System.Reflection.BindingFlags pub = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        check(typeof(Player).GetMethod("StartAttack", pub, null, new[] { typeof(Character), typeof(bool) }, null) != null
            && typeof(Player).GetMethod("GetCurrentWeapon", pub) != null && typeof(Player).GetMethod("InAttack", pub) != null,
            "auto-attack uses the native player attack surface");
        check(typeof(Player).GetMethod("IsBlocking", pub) != null && typeof(Player).GetMethod("IsStaggering", pub) != null
            && typeof(Player).GetMethod("GetStamina", pub) != null,
            "auto-attack gates on native block/stagger/stamina state");
        check(typeof(Attack).GetField("m_attackStamina")?.FieldType == typeof(float) && typeof(Attack).GetField("m_attackType") != null,
            "auto-attack reads the native attack stamina cost and attack type");
        check(typeof(ReddeqsUtilitySorcery.Abilities.IAbilitySession).IsAssignableFrom(typeof(OffensiveShiftAimSession))
            && typeof(ReddeqsUtilitySorcery.Abilities.IAbilitySessionEndReason).IsAssignableFrom(typeof(OffensiveShiftAimSession)),
            "offensive aim is a controller-managed session, not an ad-hoc update loop");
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
        // Continuous attack follow: pure pull/interrupt rules plus the native motion surface.
        float followRange = 3f;
        float comfort = Mathf.Max(followRange * OffensiveShiftFollowRules.ComfortFactor, OffensiveShiftFollowRules.MinComfort);
        check(OffensiveShiftFollowRules.PullVelocity(Vector3.zero, new Vector3(comfort - 0.1f, 0, 0), followRange) == Vector3.zero,
            "follow does not pull a target already inside melee comfort");
        var pull = OffensiveShiftFollowRules.PullVelocity(Vector3.zero, new Vector3(followRange, 0, 0), followRange);
        check(pull.x > 0f && Mathf.Abs(pull.y) < 1e-4f && pull.magnitude <= OffensiveShiftFollowRules.MaxSpeed + 1e-3f,
            "follow pulls horizontally toward an out-of-reach target, capped at max speed");
        var farPull = OffensiveShiftFollowRules.PullVelocity(Vector3.zero, new Vector3(100f, 5f, 0), followRange);
        check(Mathf.Abs(farPull.y) < 1e-4f && farPull.magnitude <= OffensiveShiftFollowRules.MaxSpeed + 1e-3f,
            "follow ignores target height and never exceeds the speed cap");
        check(OffensiveShiftFollowRules.PullVelocity(Vector3.zero, Vector3.zero, followRange) == Vector3.zero,
            "follow does not pull a coincident target");
        var rootDelta = OffensiveShiftFollowRules.RootMotionDelta(new Vector3(2f, 0, 3f), -4f);
        check(Mathf.Abs(rootDelta.x - 2f / 55f) < 1e-5f && Mathf.Abs(rootDelta.z - 3f / 55f) < 1e-5f && Mathf.Abs(rootDelta.y + 4f / 55f) < 1e-5f,
            "follow feeds root motion at the native scale while preserving vertical velocity");
        check(OffensiveShiftFollowRules.InputInterrupted(new Vector3(0.5f, 0, 0), false, false, false, false)
            && OffensiveShiftFollowRules.InputInterrupted(Vector3.zero, true, false, false, false)
            && OffensiveShiftFollowRules.InputInterrupted(Vector3.zero, false, true, false, false)
            && OffensiveShiftFollowRules.InputInterrupted(Vector3.zero, false, false, true, false)
            && OffensiveShiftFollowRules.InputInterrupted(Vector3.zero, false, false, false, true),
            "movement, jump, dodge, block and stagger each interrupt the follow");
        check(!OffensiveShiftFollowRules.InputInterrupted(Vector3.zero, false, false, false, false)
            && !OffensiveShiftFollowRules.InputInterrupted(new Vector3(0.05f, 0, 0), false, false, false, false),
            "idle or negligible drift does not interrupt the follow");
        check(typeof(Character).GetMethod("AddRootMotion", pub, null, new[] { typeof(Vector3) }, null) != null
            && typeof(Character).GetMethod("GetMoveDir", pub) != null && typeof(Character).GetMethod("InDodge", pub) != null,
            "follow uses the native root-motion channel and movement/dodge state");
        check(typeof(Player).GetMethod("IsAttached", pub) != null && typeof(Player).GetMethod("InCutscene", pub) != null
            && typeof(Player).GetMethod("IsTeleporting", pub) != null,
            "follow closes on attached/cutscene/teleporting states");
        check(typeof(OffensiveShiftAttackFollow).GetMethod("Begin", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic) != null,
            "follow window opens from a static local-owner entry point");
        check(typeof(ReddeqsUtilitySorcery.Effects.SpectralShiftVfx).GetMethod("BakeDepartureEcho", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic) != null
            && typeof(ReddeqsUtilitySorcery.Effects.SpectralShiftTrail).GetMethod("SpawnEcho", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) != null,
            "trail spawns departure-only echoes through the shared baker");
    }
}
