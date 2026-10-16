using System;
using ReddeqsUtilitySorcery.Creatures;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

internal static class EarlyProgressionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var fresh = new PlayerSorceryData { version = 3 };
        check(SorceryProgression.FirstAwakening(fresh) && fresh.TranceUnlocked && fresh.FirstAwakeningCompleted
            && fresh.slots.Count == 1 && fresh.learnedAbilities.Count == 0, "potion awakens trance and exactly one slot without learning Blink");
        check(!SorceryProgression.FirstAwakening(fresh) && fresh.slots.Count == 1, "repeat awakening cannot grant more slots");
        SorceryProgression.Learn(fresh, "blink");
        SorceryProgression.LearnModifier(fresh, "blink", "allowAirBlink");
        SorceryProgression.SetParameter(fresh, "blink", "allowAirBlink", true);
        SorceryProgression.Assign(fresh, 1, "blink");
        var loaded = SorceryDataCodec.Copy(fresh);
        check(loaded.FirstAwakeningCompleted && loaded.TranceUnlocked && !SorceryProgression.FirstAwakening(loaded)
            && SorceryProgression.Selected(loaded) == "blink" && SorceryProgression.Parameter(loaded, "blink", "allowAirBlink"),
            "awakening persists with learned abilities, assignments and active modifiers");
        var previous = new PlayerSorceryData { version = 3, TranceUnlocked = true };
        SorceryProgression.AddSlot(previous); SorceryProgression.AddSlot(previous);
        previous.slots[1].id = 7;
        var before = SorceryDataCodec.Copy(previous);
        check(!previous.FirstAwakeningCompleted && SorceryProgression.FirstAwakening(previous)
            && previous.slots.Count == 2 && previous.slots[1].id == 7, "existing debug slots retain count and IDs at first awakening");
        check(!before.FirstAwakeningCompleted && before.slots.Count == 2, "awakening does not change another character snapshot");
        var oldJson = SorceryDataCodec.Serialize(before).Replace("\"FirstAwakeningCompleted\":false,", "").Replace(",\"FirstAwakeningCompleted\":false", "");
        check(!SorceryDataCodec.Deserialize(oldJson, out _).FirstAwakeningCompleted, "old v3 without awakening flag loads as not awakened");
        var emptyDebug = new PlayerSorceryData { version = 3, initiated = true, highestUnlockedMarkTier = 1, TranceUnlocked = true };
        check(SorceryProgression.FirstAwakening(emptyDebug) && emptyDebug.slots.Count == 1, "zero-slot debug character receives first slot on potion consumption");
        check(RunicDeerRules.ProjectileThreat(new Vector3(-10, 0, 0), new Vector3(30, 0, 0), 0, Vector3.zero, 0.7f, 0.5f), "predict direct projectile before impact");
        check(!RunicDeerRules.ProjectileThreat(new Vector3(-10, 0, 0), new Vector3(-30, 0, 0), 0, Vector3.zero, 0.7f, 0.5f), "receding projectile is not a threat");
        check(!RunicDeerRules.ProjectileThreat(new Vector3(-10, 4, 0), new Vector3(30, 0, 0), 0, Vector3.zero, 0.7f, 0.5f), "projectile flying above deer does not trigger Blink");
        check(RunicDeerRules.ProjectileThreat(new Vector3(-10, 2.5f, 0), new Vector3(20, 0, 0), 20, Vector3.zero, 0.6f, 0.6f), "gravity-aware curved projectile prediction");
        check(RunicDeerRules.ProjectileThreat(new Vector3(-20, 0, 0), new Vector3(1000, 0, 0), 0, Vector3.zero, 0.5f, 0.1f), "swept trajectory catches fast projectile between samples");
        check(!RunicDeerRules.ProjectileThreat(new Vector3(-50, 0, 0), new Vector3(10, 0, 0), 0, Vector3.zero, 0.5f, 0.5f), "distant future hit outside prediction horizon is ignored");
        check(!RunicDeerRules.ProjectileThreat(Vector3.one, Vector3.zero, 0, Vector3.zero, 0.5f, 1), "stationary projectile does not cause endless blinking");
        check(!RunicDeerRules.ProjectileThreat(Vector3.zero, Vector3.right, 0, Vector3.zero, 1, 0), "invalid prediction horizon is rejected");
    }
}
