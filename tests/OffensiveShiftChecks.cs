using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using UnityEngine;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Equipment;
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
        check(OffensiveShiftRules.SurfaceBoundary(new Vector3(0, 0, -1.6f), new Vector3(0, 1, -1f), Vector3.forward, 0.6f)
            && !OffensiveShiftRules.SurfaceBoundary(new Vector3(0, 0, -1.4f), new Vector3(0, 1, -1f), Vector3.forward, 0.6f),
            "real sector surface determines minimum safe standoff independently of inflated bounds");
        check(OffensiveShiftRules.HorizontalAim(Vector3.zero, new Vector3(2f, 4f, 0)) == Vector3.right,
            "hitbox aiming is horizontal and does not aim at an offset character pivot");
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
        // Sorcerer's-mark urn agitation during offensive aim: bounded, oscillating pure math.
        check(Mathf.Abs(SorcerersMarkVisual.AimPulse(0f)) < 1e-4f, "urn aim pulse starts at zero offset");
        float aimMin = float.MaxValue, aimMax = float.MinValue;
        for (int i = 0; i < 200; i++)
        {
            var p = SorcerersMarkVisual.AimPulse(i * 0.02f);
            aimMin = Mathf.Min(aimMin, p); aimMax = Mathf.Max(aimMax, p);
        }
        check(aimMin < -0.1f && aimMax > 0.1f, "urn aim pulse visibly oscillates size/glow");
        var urnShake = SorcerersMarkVisual.AimTrembleOffset(1.234f);
        check(Mathf.Abs(urnShake.x) <= 0.03f && Mathf.Abs(urnShake.y) <= 0.03f && Mathf.Abs(urnShake.z) <= 0.03f,
            "urn aim tremble stays bounded per axis");
        check(SorcerersMarkVisual.AimTrembleOffset(0.5f) != SorcerersMarkVisual.AimTrembleOffset(0.51f),
            "urn aim tremble moves over time");
        var urnEuler = SorcerersMarkVisual.AimTrembleEuler(0.5f);
        check(Mathf.Abs(urnEuler.x) <= 3.1f && Mathf.Abs(urnEuler.y) <= 3.1f && Mathf.Abs(urnEuler.z) <= 3.1f,
            "urn aim tremble rotation stays bounded per axis");
        check(urnEuler != Vector3.zero, "urn aim tremble includes a small rotational shake");
        // Auto-attack relies on the native player attack surface; guard it against the
        // installed assembly the same way the scoped camera hooks are guarded above.
        const System.Reflection.BindingFlags pub = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        check(typeof(Player).GetMethod("StartAttack", pub, null, new[] { typeof(Character), typeof(bool) }, null) != null
            && typeof(Player).GetMethod("GetCurrentWeapon", pub) != null && typeof(Player).GetMethod("InAttack", pub) != null,
            "auto-attack uses the native player attack surface");
        check(typeof(Player).GetMethod("IsBlocking", pub) != null && typeof(Player).GetMethod("IsStaggering", pub) != null
            && typeof(Player).GetMethod("GetStamina", pub) != null,
            "auto-attack gates on native block/stagger/stamina state");
        check(typeof(Attack).GetField("m_attackHeight")?.FieldType == typeof(float)
            && typeof(Humanoid).GetField("m_currentAttack", flags)?.FieldType == typeof(Attack),
            "strike correction reads verified native attack height and exact attack instance");
        check(typeof(Attack).GetField("m_attackStamina")?.FieldType == typeof(float) && typeof(Attack).GetField("m_attackType") != null,
            "auto-attack reads the native attack stamina cost and attack type");
        check(typeof(ReddeqsUtilitySorcery.Abilities.IAbilitySession).IsAssignableFrom(typeof(OffensiveShiftAimSession))
            && typeof(ReddeqsUtilitySorcery.Abilities.IAbilitySessionEndReason).IsAssignableFrom(typeof(OffensiveShiftAimSession)),
            "offensive aim is a controller-managed session, not an ad-hoc update loop");
        AimAudio(check);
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
        var assisted = OffensiveShiftFollowRules.AssistedVelocity(new Vector3(0, -4f, 0), new Vector3(6f, 100f, 0), 0.02f);
        check(Mathf.Abs(assisted.x - 0.5f) < 1e-5f && assisted.y == -4f,
            "fixed follow limits acceleration and never injects vertical velocity");
        for (var i = 0; i < 100; i++)
            assisted = OffensiveShiftFollowRules.AssistedVelocity(assisted, Vector3.right * 6f, 0.02f);
        check(Mathf.Abs(assisted.x - 6f) < 1e-5f && assisted.y == -4f, "repeated fixed ticks cannot accumulate unlimited velocity");
        var ramp = Vector3.zero;
        for (int i = 0; i < 12; i++)
            ramp = OffensiveShiftFollowRules.RampSurfacePull(ramp, Vector3.zero, Vector3.right * 4f, 3f, 0.4f, 0.02f);
        var nativeReset = OffensiveShiftFollowRules.ApplyRampedAssist(new Vector3(0, -2f, 0), ramp);
        check(nativeReset.x > 5.9f && nativeReset.x <= 6.001f && nativeReset.y == -2f,
            "surface follow ramps independently of native attack velocity resets");
        check(OffensiveShiftFollowRules.RampSurfacePull(ramp, Vector3.zero, Vector3.right * 0.4f, 3f, 0.4f, 0.02f) == Vector3.zero,
            "surface follow stops before moving into the target");
        var knockback = new Vector3(-3f, 5f, 0);
        check(OffensiveShiftFollowRules.AssistedVelocity(knockback, Vector3.right * 6f, 0.02f) == knockback,
            "follow does not counter native knockback");
        check(!OffensiveShiftFollowRules.WithinFollowReach(Vector3.zero, Vector3.right * 7f, 3f),
            "follow releases an escaping target outside bounded reach");
        check(Enumerable.Range(0, 8).Select(OffensiveShiftRules.LandingAngle).SequenceEqual(
            new[] { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f }),
            "landing search prefers rear then flanks before frontal fallback");
        FollowInput(check);
        check(typeof(Character).GetMethod("InDodge", pub) != null && typeof(Character).GetMethod("IsStaggering", pub) != null,
            "follow respects native dodge/stagger state");
        check(typeof(Player).GetMethod("IsAttached", pub) != null && typeof(Player).GetMethod("InCutscene", pub) != null
            && typeof(Player).GetMethod("IsTeleporting", pub) != null,
            "follow closes on attached/cutscene/teleporting states");
        check(typeof(OffensiveShiftAttackFollow).GetMethod("Begin", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic) != null,
            "follow window opens from a static local-owner entry point");
        check(typeof(ReddeqsUtilitySorcery.Effects.SpectralShiftVfx).GetMethod("BakeDepartureEcho", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic) != null
            && typeof(ReddeqsUtilitySorcery.Effects.SpectralShiftTrail).GetMethod("SpawnEcho", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) != null,
            "trail spawns departure-only echoes through the shared baker");
    }

    private static void FollowInput(Action<bool, string> check)
    {
        const int forward = 1 << 0, right = 1 << 3;
        var input = new OffensiveShiftFollowInput(forward, Vector2.zero);
        check(!input.Interrupted(forward, Vector2.zero) && !input.Interrupted(forward, Vector2.zero),
            "holding the direction used to chase a target does not interrupt attack follow");
        check(!input.Interrupted(0, Vector2.zero), "releasing a pre-held movement key does not interrupt follow");
        check(input.Interrupted(forward, Vector2.zero), "pressing the same direction again interrupts follow");
        input = new OffensiveShiftFollowInput(forward, Vector2.zero);
        check(input.Interrupted(forward | right, Vector2.zero), "a new direction interrupts even while the old one is held");
        var buttons = new[] { "Forward", "Backward", "Left", "Right", "AutoRun", "Jump", "JoyJump", "Block", "JoyBlock" };
        for (int i = 0; i < buttons.Length; i++)
        {
            input = new OffensiveShiftFollowInput(1 << i, Vector2.zero);
            check(!input.Interrupted(1 << i, Vector2.zero) && !input.Interrupted(0, Vector2.zero)
                && input.Interrupted(1 << i, Vector2.zero), buttons[i] + " interrupts only on a fresh press");
        }

        input = new OffensiveShiftFollowInput(0, Vector2.up);
        check(!input.Interrupted(0, Vector2.up) && !input.Interrupted(0, new Vector2(0.04f, 0.95f)),
            "a pre-held movement stick and small variations do not interrupt follow");
        check(!input.Interrupted(0, Vector2.up * 0.5f) && !input.Interrupted(0, new Vector2(0.05f, 0f)),
            "returning the stick to neutral does not interrupt follow");
        check(input.Interrupted(0, Vector2.up * 0.5f), "moving the stick again after neutral interrupts follow");
        input = new OffensiveShiftFollowInput(0, Vector2.up);
        check(input.Interrupted(0, Vector2.right), "a deliberate change in stick direction interrupts without recentering");
        input = new OffensiveShiftFollowInput(0, Vector2.up * 0.4f);
        check(input.Interrupted(0, Vector2.up * 0.8f), "pushing a pre-held stick substantially farther interrupts follow");

        using var module = ModuleDefinition.ReadModule(typeof(OffensiveShiftAttackFollow).Assembly.Location);
        var follow = module.GetType(typeof(OffensiveShiftAttackFollow).FullName);
        string[] Calls(string method) => follow.Methods.Single(m => m.Name == method).Body.Instructions
            .Select(i => i.Operand is MethodReference called ? called.Name : null).Where(name => name != null).ToArray();
        var update = Calls("Update");
        check(!update.Contains("GetMoveDir"), "attack follow does not treat movement carried over from before the cast as fresh input");
        var begin = Calls("BeginInternal");
        var fixedTick = Calls("FixedUpdate");
        int interrupted = Array.IndexOf(fixedTick, "Interrupted");
        check(begin.Contains("ReadHeldButtons") && begin.Contains("GetJoyLeftStick") && update.Contains("ReadHeldButtons")
            && update.Contains("GetJoyLeftStick") && fixedTick.Contains("ReadHeldButtons")
            && interrupted >= 0 && interrupted < Array.IndexOf(fixedTick, "set_linearVelocity")
            && Array.IndexOf(fixedTick, "ClearStep") >= 0
            && Array.IndexOf(fixedTick, "ClearStep") < Array.IndexOf(fixedTick, "set_linearVelocity")
            && !update.Contains("AddRootMotion") && !fixedTick.Contains("AddRootMotion"),
            "follow checks input and geometry before one fixed physics write, never accumulating root motion");
        var readButtons = follow.Methods.Single(m => m.Name == "ReadHeldButtons").Body.Instructions;
        check(Calls("ReadHeldButtons").All(name => name == "GetButton")
            && readButtons.Where(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Ldstr).Select(i => (string)i.Operand).SequenceEqual(buttons),
            "follow samples the native bindings without counting directional autorepeat as input");
    }

    private static void AimAudio(Action<bool, string> check)
    {
        var assembly = typeof(OffensiveShiftAimSession).Assembly;
        using var stream = assembly.GetManifestResourceStream("ReddeqsUtilitySorcery.Assets.offensive_shift_aim.wav");
        check(stream != null, "offensive charge loop is embedded in the mod DLL");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var pcm = WavPcm16.Decode(bytes.ToArray());
        check(pcm.Channels == 2 && pcm.SampleRate == 44100 && pcm.Samples.Length == 58640 * 2,
            "offensive charge loop preserves the stereo recording without padding or trimming");
        for (var channel = 0; channel < pcm.Channels; channel++)
        {
            var steps = new float[pcm.Samples.Length / pcm.Channels - 1];
            for (var i = 0; i < steps.Length; i++)
            {
                var sample = i * pcm.Channels + channel;
                steps[i] = Math.Abs(pcm.Samples[sample + pcm.Channels] - pcm.Samples[sample]);
            }
            Array.Sort(steps);
            var seam = Math.Abs(pcm.Samples[channel] - pcm.Samples[pcm.Samples.Length - pcm.Channels + channel]);
            check(seam <= steps[(int)(steps.Length * 0.99)], "offensive charge loop seam is less abrupt than ordinary PCM steps in channel " + channel);
        }

        using var module = ModuleDefinition.ReadModule(assembly.Location);
        string[] Calls(MethodDefinition method) => method.Body.Instructions
            .Select(i => i.Operand is MethodReference called ? called.Name : null).Where(name => name != null).ToArray();
        var aim = module.GetType(typeof(OffensiveShiftAimSession).FullName);
        var tick = Calls(aim.Methods.Single(m => m.Name == "FixedTick"));
        var owner = Array.IndexOf(tick, "IsLocalOwner");
        var update = Array.IndexOf(tick, "UpdateOffensiveAimSound");
        check(owner >= 0 && update > owner && update < Array.IndexOf(tick, "ResolveAim"),
            "offensive charge sound updates for the local owner before target resolution");
        check(Calls(aim.Methods.Single(m => m.Name == "End" && m.HasParameters)).Contains("StopOffensiveAimSound"),
            "successful release and interrupted aim both stop the charge sound");
        var audio = module.GetType(typeof(ShiftAudioSystem).FullName);
        check(Calls(audio.Methods.Single(m => m.Name == "UpdateOffensiveAimSound")).Contains("set_loop"),
            "offensive charge uses Unity's continuous AudioSource loop");
        check(Calls(audio.Methods.Single(m => m.Name == "Dispose")).Contains("StopOffensiveAimSound"),
            "mod shutdown stops the offensive charge sound");
    }
}
