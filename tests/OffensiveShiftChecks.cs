using System;
using UnityEngine;
using ReddeqsUtilitySorcery.Abilities.Blink;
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
        check(!SorceryProgression.LearnModifier(data, "blink", "offensiveShift"), "offensive learning requires the base ability");
        SorceryProgression.Learn(data, "blink");
        SorceryProgression.Assign(data, 1, "blink");
        foreach (var id in new[] { "allowAirBlink", "activeDefensiveShift", "passiveDefensiveShift", "offensiveShift" })
        { SorceryProgression.LearnModifier(data, "blink", id); SorceryProgression.SetParameter(data, "blink", id, true); }
        var loaded = SorceryDataCodec.Copy(data);
        check(SorceryProgression.Parameter(loaded, "blink", "offensiveShift") && loaded.slots.Count == 1,
            "offensive learned/enabled state survives native production JSON without granting slots");
        check(!SorceryProgression.LearnModifier(loaded, "blink", "offensiveShift"), "offensive modifier cannot be learned twice");
        SorceryProgression.RevokeModifier(loaded, "blink", "offensiveShift");
        check(!SorceryProgression.Parameter(loaded, "blink", "offensiveShift")
            && SorceryProgression.Parameter(loaded, "blink", "allowAirBlink")
            && SorceryProgression.Parameter(loaded, "blink", "activeDefensiveShift")
            && SorceryProgression.Parameter(loaded, "blink", "passiveDefensiveShift"),
            "revoking offensive upgrade preserves all pre-existing Shift modifiers");
        var old = new PlayerSorceryData { version = 3 };
        SorceryProgression.FirstAwakening(old); SorceryProgression.Learn(old, "blink");
        check(!SorceryProgression.ModifierLearned(SorceryDataCodec.Copy(old), "blink", "offensiveShift"),
            "old character saves do not receive a free offensive unlock");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance;
        check(typeof(Character).GetField("m_eye", flags)?.FieldType == typeof(Transform)
            && typeof(Player).GetMethod("UpdateEyeRotation", flags) != null, "native eye access used by scoped camera easing exists");
        check(typeof(GameCamera).GetMethod("GetCameraPosition", flags)?.GetParameters().Length == 3,
            "narrow camera pose hook matches installed native method");
    }
}
