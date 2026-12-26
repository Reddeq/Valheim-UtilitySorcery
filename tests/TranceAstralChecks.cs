using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.UI;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

// Pure layout and transition checks. Unity rendering/input is verified in-game.
internal static class TranceAstralChecks
{
    private static void DischargeShapes(Action<bool, string> check)
    {
        var bolt = new TranceDischarge();
        var random = new System.Random(8079);
        var kinds = new HashSet<TranceDischarge.Shape>();
        var counts = new HashSet<int>();
        float shortest = float.MaxValue, longest = 0f;
        bool different = true, connected = true, bounded = true, distinct = true;
        for (int n = 0; n < 512; ++n)
        {
            var previous = bolt.Kind;
            bolt.Generate(random);
            different &= n == 0 || bolt.Kind != previous;
            kinds.Add(bolt.Kind);
            counts.Add(bolt.Count);
            shortest = Math.Min(shortest, bolt.Duration);
            longest = Math.Max(longest, bolt.Duration);
            bounded &= bolt.Count > 0 && bolt.Count <= 24 && bolt.Duration >= .4f && bolt.Duration <= 1f;
            for (int i = 0; i < bolt.Count; i++)
            {
                var path = bolt.Paths[i];
                bool joined = i == 0;
                for (int j = 0; j < i && !joined; j++)
                    joined = Array.IndexOf(bolt.Paths[j].Points, path.Points[0], 0, bolt.Paths[j].Segments + 1) >= 0;
                connected &= joined;
                for (int j = 0; j <= path.Segments; ++j)
                    bounded &= path.Points[j].sqrMagnitude <= .36f * .36f;
            }
            switch (bolt.Kind)
            {
                case TranceDischarge.Shape.Single: distinct &= bolt.Count == 1; break;
                case TranceDischarge.Shape.Tree: distinct &= bolt.Count >= 8; break;
                case TranceDischarge.Shape.Split: distinct &= bolt.Count >= 2 && bolt.Paths[1].Power >= .8f; break;
                case TranceDischarge.Shape.Web: distinct &= bolt.Count >= 5 && bolt.Paths[0].Points[0] == bolt.Paths[3].Points[0]; break;
                case TranceDischarge.Shape.Buried: distinct &= bolt.Depth > .85f; break;
            }
        }
        check(different && kinds.Count == 5 && counts.Count >= 10 && distinct,
            "Trance discharges vary their branching structure without repeating the previous family");
        check(connected && bounded && longest - shortest > .25f,
            "Varying pulses stay local and all generated branches join a live parent channel");
    }

    internal static void Run(Action<bool, string> check)
    {
        DischargeShapes(check);
        var lightningData = new PlayerSorceryData();
        check(TranceLightningGraphic.LearnedMask(null) == 0 &&
            TranceLightningGraphic.LearnedMask(lightningData) == 0 &&
            TranceLightningGraphic.ChooseColor(0, 0) == -1,
            "Unlearned abilities never produce trance lightning");
        lightningData.slots.Add(new AbilitySlotState { id = 1, abilityId = "shift" });
        lightningData.learnedModifiers.Add(new LearnedModifierState { abilityId = "shift", id = "airShift" });
        lightningData.learnedAbilities.Add(new LearnedAbilityState { id = "debug_success" });
        check(TranceLightningGraphic.LearnedMask(lightningData) == 0,
            "Slots, modifiers and debug abilities cannot enable lightning colors");
        lightningData.learnedAbilities.Add(new LearnedAbilityState { id = "telekinesis" });
        check(TranceLightningGraphic.LearnedMask(lightningData) == 1,
            "Learned telekinesis enables its blue hue, even without an assigned slot");
        lightningData.learnedAbilities.Add(new LearnedAbilityState { id = "clairvoyance" });
        check(TranceLightningGraphic.LearnedMask(lightningData) == 5,
            "Learning Clairvoyance independently enables the gold hue");
        for (int draw = 0; draw < 6; ++draw)
            check(TranceLightningGraphic.ChooseColor(5, draw) == (draw % 2 == 0 ? 0 : 2),
                "A character without Shift cannot receive a purple flash");
        lightningData.learnedAbilities.Add(new LearnedAbilityState { id = "shift" });
        check(TranceLightningGraphic.LearnedMask(lightningData) == 7 &&
            TranceLightningGraphic.ChooseColor(7, 0) == 0 &&
            TranceLightningGraphic.ChooseColor(7, 1) == 1 &&
            TranceLightningGraphic.ChooseColor(7, 2) == 2,
            "All three learned abilities participate in the ambient storm");
        lightningData.learnedAbilities.RemoveAll(a => a.id == "shift");
        check(TranceLightningGraphic.LearnedMask(lightningData) == 5,
            "Revoked ability becomes ineligible again");
        foreach (float duration in new[] { .44f, .65f, .96f })
            check(TranceLightningGraphic.Envelope(0f, duration) == 0f &&
                TranceLightningGraphic.Envelope(.185f * duration, duration) > .99f &&
                TranceLightningGraphic.Envelope(.7f * duration, duration) > 0f &&
                TranceLightningGraphic.Envelope(duration, duration) == 0f,
                "A trance lightning pulse has a soft rise and decay and ends fully transparent");

        float depth;
        var centered = TranceAstralLayout.Project(0, 0, 0, 0, 1920, 1080, out depth);
        check(centered.sqrMagnitude < .001f && depth > .99f,
            "2.5D root projection preserves the constellation center");
        var right = TranceAstralLayout.Project(20, 0, 0, 0, 1920, 1080, out depth);
        var left = TranceAstralLayout.Project(-20, 0, 0, 0, 1920, 1080, out depth);
        check(right.x > 0f && left.x < 0f && Mathf.Abs(right.x + left.x) < 1f,
            "screen-space rune projection is symmetric");
        check(TranceAstralLayout.ModifierOffset(0, 4, -1).x < 0f &&
            TranceAstralLayout.ModifierOffset(0, 4, 1).x > 0f,
            "four modifier positions mirror across their ability");

        check(TranceAstral2DView.IsDoubleClick(.18f, 12f, true) &&
            TranceAstral2DView.IsDoubleClick(.34f, 42f, true) &&
            !TranceAstral2DView.IsDoubleClick(.35f, 12f, true) &&
            !TranceAstral2DView.IsDoubleClick(.18f, 43f, true) &&
            !TranceAstral2DView.IsDoubleClick(.18f, 12f, false) &&
            !TranceAstral2DView.IsDoubleClick(-1f, 0f, true),
            "Double-click: bounded unscaled time, same rune and pointer tolerance");
        float Flash(float t, bool reduced = false) => TranceAstral2DLayout.Flash(t, reduced);
        check(Flash(-1f) == 0f && Flash(0f) == 1f && Flash(.08f) > 0f &&
            Flash(.08f) < 1f && Flash(.16f) == 0f && Flash(1f) == 0f &&
            Flash(0f, true) > 0f && Flash(0f, true) <= .25f,
            "one immediate light impulse decays without a rebound and respects reduced effects");

        var nodes = new List<TranceAstralNode>
        {
            new TranceAstralNode(TranceAstralKind.Mark, null, null, null,
                0, null, 0, 22, 118, true, true),
            new TranceAstralNode(TranceAstralKind.Ability, "shift", null, null,
                0, "shift", -25, 4, 112, true, true),
            new TranceAstralNode(TranceAstralKind.Modifier, "shift", "air", null,
                0, "air", -41, 17, 70, true, true),
            new TranceAstralNode(TranceAstralKind.Slot, null, null, -2,
                2, null, 0, -28, 67, false, false)
        };
        Vector2 FanOffset(int i, int count, float scale, float progress) =>
            TranceSlotFan.Offset(i, count, scale, progress);
        foreach (var canvas in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(3440, 1440) })
        {
            float unit = TranceAstral2DLayout.Scale(canvas);
            float half = canvas.x * .5f + TranceAstral2DLayout.FieldCenter(canvas);
            for (int n = 1; n <= 5; n++)
            for (int side = -1; side <= 1; side++)
            {
                float fanScale = TranceSlotFan.Scale(canvas, n);
                float radius = 34f * fanScale;
                var anchor = new Vector2(side * (178f * .85f * unit + 25f),
                    -(20f + .74f * 178f) * unit - 28f);
                for (int i = 0; i < n; i++)
                {
                    var end = FanOffset(i, n, fanScale, 1f);
                    var p = anchor + end;
                    check(FanOffset(i, n, fanScale, 0f).sqrMagnitude == 0f &&
                        Mathf.Abs(p.x) + radius < half && p.y - radius > -.39f * canvas.y + 21f &&
                        -end.y > 36f + radius,
                        "fan clears its slot, caption, dock and field edges");
                    if (i > 0)
                        check((FanOffset(i, n, fanScale, .84f) - FanOffset(i - 1, n, fanScale, .84f))
                            .sqrMagnitude > 4f * radius * radius, "fan targets separate before clicks are allowed");
                }
            }
        }
        check(TranceAstralLayout.IsRoot(nodes[0]) &&
            TranceAstralLayout.IsRoot(nodes[1]) &&
            !TranceAstralLayout.IsRoot(nodes[2]) &&
            !TranceAstralLayout.IsRoot(nodes[3]),
            "Mark and learned abilities are top-level runes");
        check(TranceAstralLayout.IsChildOf(nodes[2], nodes[1]) &&
            TranceAstralLayout.IsChildOf(nodes[3], nodes[0]) &&
            !TranceAstralLayout.IsChildOf(nodes[2], nodes[0]),
            "modifiers and slots belong to the correct screen-space parents");
        check(!TranceSlotFan.CanPick(.17f, 0f) && !TranceSlotFan.CanPick(.34f, 8f) &&
            TranceSlotFan.CanPick(.35f, 0f) && TranceSlotFan.CanPick(.17f, 23f),
            "an intentional move can choose a separated rune inside the double-click window");
        bool FanHit(float t, float x) => TranceSlotFan.Hit(new Vector2(x, 0f), 1f, t);
        var unknownRoot = new TranceAstralNode(TranceAstralKind.Ability, "locked", null, null,
            0, "locked", 0f, 0f, 112f, false, false);
        check(TranceSlotFan.IsChoice(nodes[1]) && !TranceSlotFan.IsChoice(nodes[0]) &&
            !TranceSlotFan.IsChoice(nodes[2]) && !TranceSlotFan.IsChoice(nodes[3]) &&
            !TranceSlotFan.IsChoice(unknownRoot), "only learned ability roots enter the slot fan");
        check(!FanHit(0f, 0f) && !FanHit(.10f, 0f) && FanHit(.15f, 0f) &&
            FanHit(.20f, 34f) && !FanHit(.20f, 35f), "fan hit follows the visible disc, not its aura");
        foreach (float elapsed in new[] { .05f, .15f, .20f, .33f })
        for (int count = 1; count <= 5; count++)
        for (int i = 0; i < count; i++)
        {
            float scale = TranceSlotFan.Scale(new Vector2(1280f, 720f), count);
            var delta = TranceSlotFan.Offset(i, count, scale, TranceSlotFan.Travel(elapsed));
            check(!TranceSlotFan.Hit(-delta, scale, elapsed),
                "repeat on the empty slot cannot choose a sliding rune");
            if (elapsed >= .15f)
                check(TranceSlotFan.Hit(Vector2.zero, scale, elapsed),
                    "a deliberate choice need not wait for the double-click timeout");
        }
        var editedState = new List<TranceAstralNode>(nodes);
        editedState[2] = new TranceAstralNode(TranceAstralKind.Modifier,
            "shift", "air", null, 0, "air", -41, 17, 70, true, false);
        var shiftedGeometry = new List<TranceAstralNode>(nodes);
        shiftedGeometry[2] = new TranceAstralNode(TranceAstralKind.Modifier,
            "shift", "air", null, 0, "air", -42, 17, 70, true, true);
        check(TranceAstral2DView.SameStructure(nodes, nodes) &&
            TranceAstral2DView.SameStructure(nodes, editedState) &&
            !TranceAstral2DView.SameStructure(nodes, shiftedGeometry),
            "2D Images are reused for state changes but rebuilt for geometry changes");
        var assignedSlot = new TranceAstralNode(TranceAstralKind.Slot,
            null, null, 1, 1, null, 0, -28, 67, true, true, "shift");
        var assignedInactive = new TranceAstralNode(TranceAstralKind.Slot,
            null, null, 2, 2, null, 13, -28, 67, true, false, "telekinesis");
        var empty = new TranceAstralNode(TranceAstralKind.Slot,
            null, null, 2, 2, null, 13, -28, 67, true, true);
        check(TranceAstral2DView.ClickKey(empty) != TranceAstral2DView.ClickKey(assignedInactive),
            "a slot filled between clicks cannot be cleared by a stale double click");
        var locked = new TranceAstralNode(TranceAstralKind.Slot,
            null, null, -3, 3, null, 26, -28, 67, false, false, "shift");
        check(TranceAstral2DLayout.GlowingTether(assignedSlot) &&
            TranceAstral2DLayout.GlowingTether(assignedInactive) &&
            !TranceAstral2DLayout.GlowingTether(empty) &&
            !TranceAstral2DLayout.GlowingTether(locked) &&
            TranceAstral2DLayout.GlowingTether(nodes[2]) &&
            !TranceAstral2DLayout.GlowingTether(editedState[2]),
            "equipped slots and active modifiers alone have bright tethers");
        check(TranceAstralLayout.SlotRuneAbility(assignedSlot) == "shift" &&
            assignedSlot.Slot == 1 && TranceAstralLayout.SlotRuneAbility(empty) == null &&
            TranceAstralLayout.SlotRuneAbility(locked) == null,
            "assigned, empty and locked slots display the intended rune");
        var save = new PlayerSorceryData();
        save.slots.Add(new AbilitySlotState { id = 1, abilityId = "shift" });
        save.slots.Add(new AbilitySlotState { id = 2 });
        var visual = TranceAstralLayout.Build(new AbilityRegistry(_ => { }), save);
        check(TranceAstralLayout.SlotRuneAbility(visual.Find(n =>
            n.Kind == TranceAstralKind.Slot && n.Slot == 1)) == "shift",
            "persisted slot assignment reaches the 2D constellation");
        var markTint = TranceAstral2DView.MarkTint;
        check(Mathf.Abs(markTint.r - .6f) < .001f &&
            Mathf.Abs(markTint.g - .85f) < .001f &&
            Mathf.Abs(markTint.b - 1f) < .001f,
            "Trance central Mark shares the player's pale-blue default rune tint");
        var screen = new Vector2(1920f, 1080f);
        check(TranceAstral2DLayout.FieldCenter(screen) < 0f &&
            TranceAstral2DLayout.Scale(new Vector2(1280f, 720f)) <
                TranceAstral2DLayout.Scale(screen),
            "the rune field reserves right-hand writing space and scales down");
        foreach (var viewport in new[] { screen, new Vector2(1280f, 720f), new Vector2(3440f, 1440f) })
        {
            var first = TranceAstralLayout.AbilityLocation(0, 3);
            var middle = TranceAstralLayout.AbilityLocation(1, 3);
            var last = TranceAstralLayout.AbilityLocation(2, 3);
            check(first.x == -32f && middle.x == 0f && last.x == 32f,
                "three ability roots use the compact symmetric arc");
            var l = TranceAstral2DLayout.RootHome(new TranceAstralNode(TranceAstralKind.Ability,
                "left", null, null, 0, "left", first.x, first.y, 112f, true, false), viewport);
            var m = TranceAstral2DLayout.RootHome(new TranceAstralNode(TranceAstralKind.Ability,
                "middle", null, null, 0, "middle", middle.x, middle.y, 112f, true, false), viewport);
            var r = TranceAstral2DLayout.RootHome(new TranceAstralNode(TranceAstralKind.Ability,
                "right", null, null, 0, "right", last.x, last.y, 112f, true, false), viewport);
            check(m.x-l.x > 112f * 1.12f * TranceAstral2DLayout.Scale(viewport) &&
                r.x-m.x > 112f * 1.12f * TranceAstral2DLayout.Scale(viewport) &&
                Mathf.Abs((m.x-l.x)-(r.x-m.x)) < 1f,
                "compact roots remain distinct and symmetric at common viewport sizes");
        }
        var rightmost = new TranceAstralNode(TranceAstralKind.Ability,
            "fourth", null, null, 0, "fourth", TranceAstralLayout.AbilityLocation(3, 4).x, 4f, 112f, false, false);
        float field = screen.x - 470f * TranceAstral2DLayout.DockScale(screen) - 26f;
        check(TranceAstral2DLayout.RootHome(rightmost, screen).x <
            TranceAstral2DLayout.FieldCenter(screen) + field * .5f,
            "wide arcs stay outside the information panel");
        check(TranceAstralLayout.ChildArrival(0f, 0) == 0f &&
            TranceAstralLayout.ChildArrival(3f, 7) == 1f &&
            TranceAstralLayout.ChildArrival(.3f, 0) >
                TranceAstralLayout.ChildArrival(.3f, 3),
            "children unfold with staggered animation");
        check(TranceAstralLayout.ThreadBrightness(false, 1f, 0) == .22f &&
            TranceAstralLayout.ThreadBrightness(true, 0f, 0) > .7f &&
            Mathf.Abs(TranceAstralLayout.ThreadOffset(0f, 1f, 2, true)) < .0001f &&
            Mathf.Abs(TranceAstralLayout.ThreadOffset(1f, 1f, 2, true)) < .0001f,
            "energy tethers pulse but remain anchored to both runes");
        check(TranceFogWriting.Revealed(-1f) == 0f &&
            TranceFogWriting.Revealed(TranceFogWriting.RevealDelay) == 0f &&
            TranceFogWriting.Revealed(TranceFogWriting.RevealSeconds +
                TranceFogWriting.RevealDelay) == 1f,
            "ghost text has a bounded slow reveal");
        float Ink(float t, bool old) => TranceFogWriting.PageInk(t, old);
        check(Ink(0f, false) >= .95f && Ink(.06f, false) > Ink(0f, false) &&
            Ink(.12f, false) == 1f && Ink(0f, true) <= .10f &&
            Ink(.04f, true) > 0f && Ink(.08f, true) == 0f,
            "new text is readable immediately and old text fades within 80 ms");
        var drift = TranceFogWriting.Drift(2.7f, .9f, 12f, 10f);
        check(Mathf.Abs(drift.x) <= 12f && Mathf.Abs(drift.y) <= 10f &&
            TranceFogWriting.ArrivalOffset(1f, 9f, -18f).sqrMagnitude < .001f,
            "whole writing blocks drift but settle after their arrival");
        var warm = TranceFogWriting.ReadableInk(new Color(.9f, .35f, .12f), false);
        var cool = TranceFogWriting.ReadableInk(new Color(.18f, .6f, .95f), false);
        check(warm.r > cool.r && cool.b > warm.b &&
            warm.r < .25f && cool.b < .26f &&
            TranceFogWriting.ReadableInk(null, true).r < .2f,
            "ability/state hues remain distinct and legible on white fog");
        check(Mathf.Abs(TranceFogClearingImage.RemainingOpacity(0f, 1f) - .34f) < .001f &&
            Mathf.Abs(TranceFogClearingImage.RemainingOpacity(2f, 1f) - 1f) < .001f,
            "fog opens softly only behind writing");
        check(TrancePlayerFocus.DiveProgress(-1f) == 0f &&
            TrancePlayerFocus.DiveProgress(TrancePlayerFocus.DiveSeconds) == 1f &&
            TrancePlayerFocus.ExitCameraDepth(.9f, 0f) == 1f &&
            TrancePlayerFocus.ExitCameraDepth(.9f, .9f) == 0f &&
            TrancePlayerFocus.ExitWorldOpacity(.9f, 0f) == 0f &&
            TrancePlayerFocus.ExitWorldOpacity(.9f, .9f) == 1f,
            "entrance and exit use matching reversible camera curves");
        check(TranceAstralLayout.RuneArrival(TrancePlayerFocus.DiveSeconds, 0) == 0f &&
            TranceAstralLayout.RuneArrival(4f, 20) == 1f &&
            TranceAstralBackdrop.Opacity(TranceAstralBackdrop.OpaqueAfterSeconds) == 1f,
            "runes emerge after the world is concealed");
        check(TrancePlayerFocus.EntryFogOpacity(0f)==0f
            && TrancePlayerFocus.EntryFogOpacity(.9f)==1f
            && TrancePlayerFocus.ExitFogOpacity(.9f,0f)==1f
            && TrancePlayerFocus.ExitFogOpacity(.9f,.9f)==0f
            && Mathf.Abs(TrancePlayerFocus.EntryFogOpacity(.4f)
                -TrancePlayerFocus.ExitFogOpacity(.4f,0f))<.001f,
            "screen-space fog fades over the native camera with continuous partial-entry reversal");
    }
}
