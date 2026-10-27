using System;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Equipment;
using UnityEngine;

internal static class MarkReactionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var violet = new Color(178f / 255f, 102f / 255f, 1f, 1f);
        var green = new Color(0.2f, 1f, 0.3f, 1f);
        var state = new AbilityVisualReactionState();
        check(state.Sample(0f).Weight == 0f, "Mark starts idle");
        state.Start("shift", violet, 0f, 1f);
        check(state.Sample(0f).Weight == 0f, "Mark reaction has no initial intensity jump");
        check(Near(state.Sample(0.05f).Weight, 0.5f), "Mark attack smoothly reaches half strength");
        check(Near(state.Sample(0.1f).Weight, 1f), "Mark attack completes in 0.1 seconds");
        check(Near(state.Sample(0.8f).Weight, 1f), "one-second instant reaction includes full active phase");
        var fading = state.Sample(0.9f).Weight;
        check(Near(fading, 0.5f), "instant reaction includes 0.2 second release");
        state.Start("shift", violet, 0.9f, 1f);
        check(Near(state.Sample(0.9f).Weight, fading), "repeated Shift continues smoothly during release");
        check(Near(state.Sample(1f).Weight, 1f) && state.Sample(1.9f).Weight == 0f,
            "repeated Shift refreshes its end time without concurrent tracks");
        state.Start("shift", violet, 2f, 1f);
        check(state.Sample(5f).Weight == 0f, "instant reaction expires even without intermediate frame samples");

        state.Start("held-a", violet, 10f);
        state.Start("held-b", green, 10.2f);
        state.Sample(10.2f);
        check(Near(state.Sample(10.3f).ActiveColor.g, green.g), "latest active ability selects its own colour");
        check(Near(state.Sample(100f).Weight, 1f), "continuous reactions stay active until explicit completion");
        state.Stop("held-b", 100f);
        check(Near(state.Sample(100.3f).Weight, 1f), "stopping one ability preserves another active ability");
        check(Near(state.Sample(100.5f).ActiveColor.g, violet.g), "colour returns smoothly to remaining active ability");
        state.Stop("held-a", 101f);
        check(Near(state.Sample(101.1f).Weight, 0.5f) && state.Sample(101.3f).Weight == 0f,
            "stopping last continuous ability smoothly restores idle");
        state.Stop("unknown", 102f);
        check(state.Sample(102f).Weight == 0f, "stopping unknown ability is harmless");

        state.Start("shift", violet, 110f, 1f);
        var before = state.Sample(110.9f).Weight;
        state.Stop("shift", 110.9f);
        check(Near(state.Sample(110.9f).Weight, before) && state.Sample(111f).Weight == 0f,
            "stopping an instant release preserves continuity and original deadline");
        state.Start("held", violet, 120f);
        state.Clear();
        check(state.Sample(121f).Weight == 0f, "unequip/death/disable clear all held reactions");
        var otherPlayer = new AbilityVisualReactionState();
        state.Start("held", green, 122f);
        check(otherPlayer.Sample(123f).Weight == 0f && Near(state.Sample(123f).Weight, 1f),
            "player reaction timelines are independent");
        var legacy = new AbilityDefinition("existing", "$name", "$description");
        var coloured = new AbilityDefinition("coloured", "$name", "$description", green);
        check(!legacy.ActivationColor.HasValue && coloured.ActivationColor.Value.Equals(green),
            "ability metadata supports per-ability colour while preserving configurable fallback");
    }
    private static bool Near(float a, float b) => Math.Abs(a - b) < 0.001f;
}
