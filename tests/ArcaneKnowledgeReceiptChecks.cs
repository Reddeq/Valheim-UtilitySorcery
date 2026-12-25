using System;
using ReddeqsUtilitySorcery.Equipment;

internal static class ArcaneKnowledgeReceiptChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var t = new ArcaneKnowledgeReceiptTimeline();
        t.Grant(0, 0); t.Grant(-1, .1f);
        check(!t.Active, "invalid knowledge receipts never create an animation");
        t.Grant(2, 1); t.Grant(3, 1.1f);
        check(t.Active && t.Amount == 5 && t.Advance(1.2f) > 0f, "nearby receipts coalesce without restarting the current fade");
        t.Grant(4, 1.8f); t.Grant(6, 1.9f);
        check(t.Amount == 5, "late receipts do not replace an in-progress amount");
        check(t.Advance(3f) == 0f && t.Amount == 10, "late receipts form a single queued animation");
        t.Advance(5f);
        check(!t.Active, "completed reward returns to the ordinary rune");
        t.Grant(long.MaxValue, 6); t.Grant(1, 6.05f);
        check(t.Amount == long.MaxValue, "visual aggregation never wraps an amount");
        t.Clear();
        check(!t.Active && t.Amount == 0, "teardown clears the in-flight and queued receipt");
        var first = ArcaneKnowledgeReceiptTimeline.Frame(0, false);
        var middle = ArcaneKnowledgeReceiptTimeline.Frame(.95f, false);
        var last = ArcaneKnowledgeReceiptTimeline.Frame(ArcaneKnowledgeReceiptTimeline.Duration, false);
        var reduced = ArcaneKnowledgeReceiptTimeline.Frame(.95f, true);
        check(first.Blend == 0 && first.NumberAlpha == 0 && last.Blend == 0 && last.NumberAlpha == 0,
            "both ends of reward crossfade restore exactly the normal rune");
        check(middle.Blend == 1 && middle.NumberAlpha == 1 && middle.Rise > 0,
            "knowledge replaces the rune, and its number rises into view");
        check(reduced.Rise < middle.Rise && reduced.Glimmer == 1 && reduced.NumberAlpha == middle.NumberAlpha,
            "reduced effects preserve the receipt while removing shimmer and reducing drift");
        check(ArcaneKnowledgeReceiptFx.FormatAmount(5) == "+5", "knowledge amount uses only the requested numeric notation");
    }
}
