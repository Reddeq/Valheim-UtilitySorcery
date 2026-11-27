using System;
using ReddeqsUtilitySorcery.Effects;

internal static class ClairvoyancePerceptionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(ClairvoyanceCategories.Classify("Beehive(Clone)") == PerceptionCategory.Special
            && ClairvoyanceCategories.Classify("piece_beehive") == PerceptionCategory.None
            && ClairvoyanceCategories.Classify("Pickable_Mushroom") == PerceptionCategory.Food
            && ClairvoyanceCategories.Classify("Pickable_Thistle") == PerceptionCategory.Alchemy
            && ClairvoyanceCategories.Classify("MineRock_Tin") == PerceptionCategory.Minerals
            && ClairvoyanceCategories.Classify("MineRock_Stone") == PerceptionCategory.None,
            "resource registry separates natural hives, crops, ores and ordinary rocks");
        check(ClairvoyanceCategories.Mask(null) == 247 && ClairvoyanceCategories.Mask(0) == 0
            && ClairvoyanceCategories.Mask(255) == 255, "perception filter defaults, all and none");
        check(ClairvoyanceCategories.Opacity(.55f, true) < .25f && ClairvoyanceCategories.Opacity(.55f, false) < .3f,
            "existing installations also receive reduced highlight brightness");
        check(!ClairvoyancePerception.IsThreat(true, false, true), "tamed creatures are friendly even if the native relationship is hostile");
        check(!ClairvoyancePerception.IsThreat(false, true, true), "passive animals such as deer remain green");
        check(!ClairvoyancePerception.IsThreat(false, false, false), "neutral native relationship remains green");
        check(ClairvoyancePerception.IsThreat(false, false, true), "untamed hostile attacking creatures are red");
        check(ClairvoyancePerception.ScanInterval == .25f && ClairvoyancePerception.FadeSeconds == .4f
            && ClairvoyancePerception.MaximumCreatures == 48 && ClairvoyancePerception.MaximumResources == 96,
            "Clairvoyance perception scan, fade and nearest target budgets");
    }
}
