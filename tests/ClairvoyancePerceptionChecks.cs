using System;
using ReddeqsUtilitySorcery.Effects;

internal static class ClairvoyancePerceptionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(!ClairvoyancePerception.IsThreat(true, false, true), "tamed creatures are friendly even if the native relationship is hostile");
        check(!ClairvoyancePerception.IsThreat(false, true, true), "passive animals such as deer remain green");
        check(!ClairvoyancePerception.IsThreat(false, false, false), "neutral native relationship remains green");
        check(ClairvoyancePerception.IsThreat(false, false, true), "untamed hostile attacking creatures are red");
        check(ClairvoyancePerception.ScanInterval == .25f && ClairvoyancePerception.FadeSeconds == .4f
            && ClairvoyancePerception.MaximumCreatures == 48 && ClairvoyancePerception.MaximumResources == 96,
            "Clairvoyance perception scan, fade and nearest target budgets");
    }
}
