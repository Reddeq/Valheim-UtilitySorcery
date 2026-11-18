using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.UI;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

// Pure offline checks; the visual/input wiring requires a real Valheim client.
internal static class TranceAstralChecks
{
    internal static void Run(Action<bool, string> check)
    {
        float depth;
        var centered = TranceAstralLayout.Project(0, 0, 0, 0, 1920, 1080, out depth);
        check(centered.sqrMagnitude < .001f && depth > .99f,
            "astral forward projection is centered");
        var right = TranceAstralLayout.Project(20, 0, 0, 0, 1920, 1080, out depth);
        var left = TranceAstralLayout.Project(-20, 0, 0, 0, 1920, 1080, out depth);
        check(right.x > 0 && left.x < 0 && Mathf.Abs(right.x + left.x) < 1,
            "astral perspective respects horizontal directions");
        var raised = TranceAstralLayout.Project(0, 20, 0, 0, 1920, 1080, out depth);
        check(raised.y > 0, "astral perspective respects elevation");
        var looking = TranceAstralLayout.Project(20, -12, 20, -12, 1920, 1080, out depth);
        check(looking.sqrMagnitude < .001f && depth > .99f,
            "moving virtual gaze re-centers the selected angle");
        var behind = TranceAstralLayout.Project(180, 0, 0, 0, 1920, 1080, out depth);
        check(depth < 0 && behind.x == float.MaxValue,
            "astral projection rejects nodes behind gaze");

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
        check(TranceAstralLayout.Hover(nodes, 0, 22, 1920, 1080) == 0,
            "Mark can be aimed at without colliders");
        check(TranceAstralLayout.Hover(nodes, -25, 4, 1920, 1080) == 1,
            "ability selection uses projected position");
        check(TranceAstralLayout.Hover(nodes, -41, 17, 1920, 1080) == 2,
            "modifier selection uses projected position");
        check(TranceAstralLayout.Hover(nodes, 0, -28, 1920, 1080) == 3,
            "locked slot remains a distinct selectable preview");
        check(TranceAstralLayout.Hover(nodes, 40, 0, 1920, 1080) == -1,
            "empty space does not select any rune");
        check(TranceAstralLayout.Hover(nodes, 0, 22, 0, 0) == -1,
            "invalid canvas size has no false hover");

        float yaw = 0, pitch = 0;
        TranceAstralLayout.MoveGaze(ref yaw, ref pitch, 10000, 10000);
        check(yaw == TranceAstralLayout.MaximumYaw &&
            pitch == TranceAstralLayout.MaximumPitch,
            "virtual gaze is bounded and never rotates the player");
        TranceAstralLayout.MoveGaze(ref yaw, ref pitch, -10000, -10000);
        check(yaw == -TranceAstralLayout.MaximumYaw &&
            pitch == TranceAstralLayout.MinimumPitch, "gaze clamp works in both directions");
        check(TranceAstralLayout.ModifierOffset(0, 4, -1).x < 0 &&
            TranceAstralLayout.ModifierOffset(0, 4, 1).x > 0,
            "modifier constellation mirrors across the central Mark");
        // The new hierarchical mode initially exposes only the Mark and
        // top-level abilities. Slots and modifiers live under their parent.
        check(TranceAstralLayout.IsRoot(nodes[0]) &&
            TranceAstralLayout.IsRoot(nodes[1]) &&
            !TranceAstralLayout.IsRoot(nodes[2]) &&
            !TranceAstralLayout.IsRoot(nodes[3]),
            "only Mark and main abilities are top-level astral runes");
        var unchanged = new List<TranceAstralNode>(nodes);
        check(TranceAstralLayout.SameSceneNodes(nodes, unchanged),
            "unchanged astral scene is reused across page navigation");
        var editedState = new List<TranceAstralNode>(nodes);
        editedState[2] = new TranceAstralNode(TranceAstralKind.Modifier,
            "shift", "air", null, 0, "air", -41, 17, 70, true, false);
        check(!TranceAstralLayout.SameSceneNodes(nodes, editedState),
            "toggling a modifier invalidates the cached rune visuals");
        var shiftedGeometry = new List<TranceAstralNode>(nodes);
        shiftedGeometry[2] = new TranceAstralNode(TranceAstralKind.Modifier,
            "shift", "air", null, 0, "air", -42, 17, 70, true, true);
        check(!TranceAstralLayout.SameSceneNodes(nodes, shiftedGeometry) &&
            !TranceAstralLayout.SameSceneNodes(nodes, new List<TranceAstralNode>()),
            "changing the layout or number of runes forces reconstruction");
        var assignedSlot = new TranceAstralNode(TranceAstralKind.Slot,
            null, null, 1, 1, null, 0, -28, 67, true, true, "shift");
        var emptySlot = new TranceAstralNode(TranceAstralKind.Slot,
            null, null, 2, 2, null, 13, -28, 67, true, false);
        var lockedSlot = new TranceAstralNode(TranceAstralKind.Slot,
            null, null, -3, 3, null, 26, -28, 67, false, false, "shift");
        var assignedButNotSelected = new TranceAstralNode(TranceAstralKind.Slot,
            null, null, 2, 2, null, 13, -28, 67, true, false, "telekinesis");
        var emptyButSelected = new TranceAstralNode(TranceAstralKind.Slot,
            null, null, 2, 2, null, 13, -28, 67, true, true);
        check(TranceAstral2DLayout.GlowingTether(assignedSlot) &&
            TranceAstral2DLayout.GlowingTether(assignedButNotSelected),
            "every populated slot illuminates its Mark connection regardless of selected slot");
        check(!TranceAstral2DLayout.GlowingTether(emptySlot) &&
            !TranceAstral2DLayout.GlowingTether(emptyButSelected) &&
            !TranceAstral2DLayout.GlowingTether(lockedSlot),
            "empty and locked slots retain subdued Mark connections");
        check(TranceAstral2DLayout.GlowingTether(nodes[2]) &&
            !TranceAstral2DLayout.GlowingTether(editedState[2]),
            "existing active modifier tether behavior is unchanged");
        var previouslyEmptySlot = new TranceAstralNode(TranceAstralKind.Slot,
            null, null, 1, 1, null, 0, -28, 67, true, true);
        check(!TranceAstralLayout.SameSceneNodes(
            new[] { previouslyEmptySlot }, new[] { assignedSlot }),
            "slot assignment updates the rune instead of reusing the old icon");
        check(TranceAstral2DView.SameStructure(nodes, new List<TranceAstralNode>(nodes)),
            "2D view keeps visual objects when the constellation is unchanged");
        check(TranceAstral2DView.SameStructure(nodes, editedState),
            "2D view keeps objects when only modifier activation changes");
        check(!TranceAstral2DView.SameStructure(nodes, shiftedGeometry),
            "2D view rebuilds on actual layout changes");
        var screen2D = new Vector2(1920f, 1080f);
        check(TranceAstral2DLayout.FieldCenter(screen2D) < 0f &&
            TranceAstral2DLayout.RootHome(nodes[0], screen2D).y >
            TranceAstral2DLayout.RootHome(nodes[1], screen2D).y,
            "2.5D projection reserves the right panel and retains Mark elevation");
        var rightmost = new TranceAstralNode(TranceAstralKind.Ability,
            "fourth", null, null, 0, "fourth", 56f, 4f, 112f, false, false);
        float field = screen2D.x - 470f * TranceAstral2DLayout.DockScale(screen2D) - 26f;
        check(TranceAstral2DLayout.RootHome(rightmost, screen2D).x <
            TranceAstral2DLayout.FieldCenter(screen2D) + field * .5f,
            "wide rune arcs stay clear of the classic information panel");
        check(TranceAstral2DLayout.Scale(new Vector2(1280f, 720f)) <
            TranceAstral2DLayout.Scale(screen2D),
            "2.5D rune composition scales down for smaller windows");
        check(TranceAstralLayout.SlotRuneAbility(assignedSlot) == "shift" &&
            assignedSlot.Ability == null && assignedSlot.Slot == 1,
            "occupied slot shows assigned Shift rune but remains a slot selection");
        check(TranceAstralLayout.SlotRuneAbility(emptySlot) == null &&
            TranceAstralLayout.SlotRuneAbility(lockedSlot) == null,
            "empty and locked slots keep their base rune and lock presentation");
        // Verify the real persisted assignment makes it through Build(), not
        // only a synthetic visual node with a manually supplied ability ID.
        var savedSlots = new PlayerSorceryData();
        savedSlots.slots.Add(new AbilitySlotState { id = 1, abilityId = "shift" });
        savedSlots.slots.Add(new AbilitySlotState { id = 2 });
        var fromSave = TranceAstralLayout.Build(new AbilityRegistry(_ => { }), savedSlots);
        var assignedFromSave = fromSave.Find(node =>
            node.Kind == TranceAstralKind.Slot && node.Slot == 1);
        var emptyFromSave = fromSave.Find(node =>
            node.Kind == TranceAstralKind.Slot && node.Slot == 2);
        check(TranceAstralLayout.SlotRuneAbility(assignedFromSave) == "shift" &&
            TranceAstralLayout.SlotRuneAbility(emptyFromSave) == null,
            "persisted assignment selects the ability rune; empty slot keeps the Mark rune");
        check(TranceAstralLayout.ThreadBrightness(false, 1f, 0) == .22f,
            "inactive modifier tether stays faint");
        float active0 = TranceAstralLayout.ThreadBrightness(true, 0f, 0);
        float active1 = TranceAstralLayout.ThreadBrightness(true, 1f, 0);
        check(active0 > .7f && active1 > .7f &&
            Mathf.Abs(active0 - active1) > .01f,
            "active modifier tether is much brighter and softly pulses");
        check(Mathf.Abs(TranceAstralLayout.ThreadOffset(0f, 1f, 2, true)) < .0001f &&
            Mathf.Abs(TranceAstralLayout.ThreadOffset(1f, 1f, 2, true)) < .0001f,
            "waving tether remains attached to both runes");
        float activeArc = TranceAstralLayout.ThreadOffset(.5f, 1f, 2, true);
        float idleArc = TranceAstralLayout.ThreadOffset(.5f, 1f, 2, false);
        check(activeArc > idleArc && activeArc > .07f,
            "active tether has a visible arc instead of a straight beam");
        check(Mathf.Abs(TranceAstralLayout.ThreadOffset(.5f, 1f, 2, true) -
            TranceAstralLayout.ThreadOffset(.5f, 2.7f, 2, true)) > .008f,
            "active tether bends and sways gradually over time");

        check(TranceAstralLayout.RootKey(nodes[0]) == "@mark" &&
            TranceAstralLayout.RootKey(nodes[1]) == "shift",
            "root groups have stable keys for UI state preservation");
        var futureAbility = new TranceAstralNode(TranceAstralKind.Ability,
            "clairvoyance", null, null, 0, "clairvoyance", 0f, 4f,
            112f, false, false);
        check(TranceAstralLayout.IsRoot(futureAbility) &&
            TranceAstralLayout.RootKey(futureAbility) == "clairvoyance",
            "future registered abilities are top-level without a hardcoded list");
        var pairLeft = TranceAstralLayout.AbilityLocation(0, 2);
        var pairRight = TranceAstralLayout.AbilityLocation(1, 2);
        check(pairLeft.x == -25f && pairRight.x == 25f &&
            pairLeft.y == pairRight.y,
            "current Shift/Telekinesis retain a balanced top-level arc");
        var firstRow = TranceAstralLayout.AbilityLocation(0, 6);
        var secondRow = TranceAstralLayout.AbilityLocation(4, 6);
        check(firstRow.y > secondRow.y &&
            firstRow.x < secondRow.x &&
            TranceAstralLayout.AbilityLocation(5, 6).x > secondRow.x,
            "new abilities wrap to lower rows instead of overlapping root runes");
        check(TranceAstralLayout.IsChildOf(nodes[3], nodes[0]) &&
            !TranceAstralLayout.IsChildOf(nodes[3], nodes[1]),
            "ability slots belong only to the Mark");
        check(TranceAstralLayout.IsChildOf(nodes[2], nodes[1]) &&
            !TranceAstralLayout.IsChildOf(nodes[2], nodes[0]),
            "modifiers belong to their own ability and never to the Mark");
        var otherModifier = new TranceAstralNode(TranceAstralKind.Modifier,
            "telekinesis", "quick_throw", null, 0, "quick_throw", 10, 12, 70,
            true, true);
        check(!TranceAstralLayout.IsChildOf(otherModifier, nodes[1]),
            "opening Shift does not reveal Telekinesis modifiers");
        check(TranceAstralLayout.FocusedRootPosition(origin: Vector3.zero, yaw: 0f).z <
            TranceAstralLayout.RecessedRootPosition(new Vector3(0f, 0f, 3f), 0f).z,
            "focused parent comes forward and unselected roots recede");
        var leftSlot = TranceAstralLayout.ChildOffset(0, 3, true);
        var rightSlot = TranceAstralLayout.ChildOffset(2, 3, true);
        check(leftSlot.x < 0f && rightSlot.x > 0f &&
            Mathf.Abs(leftSlot.y - rightSlot.y) < .001f,
            "Mark children open as a symmetric row of three ability slots");
        var firstModifier = TranceAstralLayout.ChildOffset(0, 4, false);
        var oppositeModifier = TranceAstralLayout.ChildOffset(2, 4, false);
        check(firstModifier.x * oppositeModifier.x < 0f &&
            firstModifier.y * oppositeModifier.y < 0f,
            "ability modifiers form a balanced constellation around their parent");
        var focused = TranceAstralLayout.FocusedRootPosition(Vector3.zero, 0f);
        var restingAbility = TranceAstralLayout.WorldPosition(nodes[1],
            Vector3.zero, 0f);
        var restingMark = TranceAstralLayout.WorldPosition(nodes[0],
            Vector3.zero, 0f);
        check(restingAbility.magnitude > 4.75f && restingMark.magnitude > 5.2f,
            "resting root runes sit substantially farther from the viewer");
        check(focused.y < restingAbility.y && focused.z > 3.65f &&
            focused.magnitude < restingAbility.magnitude,
            "focused rune remains lowered and nearer than unselected roots");
        var recessed = TranceAstralLayout.RecessedRootPosition(restingAbility, 0f);
        check(recessed.z > restingAbility.z + 1.9f,
            "unselected roots retreat deeper into the fog");
        var frontTop = TranceAstralLayout.ChildOffset(0, 4, false);
        var frontBottom = TranceAstralLayout.ChildOffset(2, 4, false);
        check(frontTop.y < .4f && frontBottom.y < -.9f &&
            frontTop.z > .65f && frontBottom.z > .65f &&
            Mathf.Abs(frontTop.x) > 0.95f,
            "modifier seals spread farther horizontally and vertically around the parent");
        // The four child discs should be separated from the parent's visible
        // edge, not merely have different world positions. Validate projected
        // circles at a typical 1080p/64-degree first-person perspective.
        var lens = 540f / Mathf.Tan(32f * Mathf.Deg2Rad);
        var projectedParent = new Vector2(0f,
            lens * (focused.y - 1.28f) / focused.z);
        var parentRadius = lens * (112f / 140f) * .5f / focused.z;
        var childPixels = new Vector2[4];
        var childRadius = 0f;
        for (int i = 0; i < 4; ++i)
        {
            var child = focused + TranceAstralLayout.ChildOffset(i, 4, false);
            childPixels[i] = new Vector2(
                lens * child.x / child.z, lens * (child.y - 1.28f) / child.z);
            childRadius = lens * (70f / 140f) * .5f / child.z;
            check(Vector2.Distance(projectedParent, childPixels[i]) >
                parentRadius + childRadius + 20f,
                "modifier " + i + " does not crowd the selected rune");
        }
        for (int a = 0; a < childPixels.Length; ++a)
            for (int b = a + 1; b < childPixels.Length; ++b)
                check(Vector2.Distance(childPixels[a], childPixels[b]) >
                    childRadius * 2f + 25f,
                    "modifier discs " + a + "/" + b + " remain individually readable");
        // Use the fallback seated eye height and a 64-degree vertical FOV.
        // With the actual world positions, both upper and lower satellites
        // must remain safely inside the visible camera frame.
        const float eyeHeight = 1.28f;
        const float halfCameraFov = 32f;
        for (int i = 0; i < 4; ++i)
        {
            var satellite = focused + TranceAstralLayout.ChildOffset(i, 4, false);
            var angle = Mathf.Atan2(satellite.y - eyeHeight, satellite.z) *
                Mathf.Rad2Deg;
            check(Mathf.Abs(angle) < halfCameraFov - 6f,
                "modifier " + i + " has a safe vertical screen margin");
        }
        var slotWorld = focused + TranceAstralLayout.ChildOffset(1, 3, true);
        check(slotWorld.y > .3f && slotWorld.z > focused.z,
            "Mark ability slots remain visible below the lower focus position");
        check(TranceAstralLayout.ChildArrival(0f, 0) == 0f &&
            TranceAstralLayout.ChildArrival(3f, 7) == 1f &&
            TranceAstralLayout.ChildArrival(.3f, 0) >
                TranceAstralLayout.ChildArrival(.3f, 3),
            "child runes unfold sequentially instead of appearing all at once");
        check(TranceAstralLayout.HitCursor(new Vector2(10, 10),
            new Vector2(20, 10), 11f) &&
            !TranceAstralLayout.HitCursor(new Vector2(10, 10),
                new Vector2(20, 10), 8f),
            "mouse cursor selects projected rune circles without world colliders");
        check(TranceAstralLayout.VerticalFov > 50 &&
            TranceAstralLayout.VerticalFov < 90,
            "initial vertical FOV remains usable in narrow spaces");

        // World-space constellations must really live around the seated
        // player: their position cannot depend on a camera or pixel location.
        var origin = new Vector3(10f, 3f, 20f);
        var worldMark = TranceAstralLayout.WorldPosition(nodes[0], origin, 0f);
        var worldAbility = TranceAstralLayout.WorldPosition(nodes[1], origin, 0f);
        var worldSlot = TranceAstralLayout.WorldPosition(nodes[3], origin, 0f);
        check(worldMark.y > worldAbility.y && worldAbility.y > worldSlot.y,
            "Mark floats above abilities and ability seals hover near the player's feet");
        check(worldAbility.x < origin.x && worldAbility.z > origin.z,
            "Shift is placed physically to the left and in front of the player");
        var turned = TranceAstralLayout.WorldPosition(nodes[1], origin, 90f);
        check(Mathf.Abs((turned.x - origin.x) - (worldAbility.z - origin.z)) < .001f &&
            Mathf.Abs((turned.z - origin.z) + (worldAbility.x - origin.x)) < .001f,
            "world runes retain their 3D relative geometry when the player faces east");
        check((worldMark - origin).magnitude > 2f &&
            (worldSlot - origin).magnitude > 1f,
            "runes have tangible distance from the hero, not screen coordinates");
        check(TrancePlayerFocus.FirstPersonPitch(11f, 7f) == 4f &&
            TrancePlayerFocus.FirstPersonPitch(11f, -7f) == 18f,
            "mouse up looks upward in first person");
        check(TrancePlayerFocus.FirstPersonPitch(11f, 999f) == -75f &&
            TrancePlayerFocus.FirstPersonPitch(11f, -999f) == 75f,
            "first-person camera cannot flip vertically");

        var cameraBehind = new Vector3(0f, 0f, -4f);
        var straightRune = TranceAstralView.RuneFacing(Vector3.zero, cameraBehind);
        check(Vector3.Dot(straightRune * Vector3.back, cameraBehind.normalized) > .999f,
            "rune's actual sprite front (-Z) faces the orbit camera");
        check(Vector3.Dot(straightRune * Vector3.right, Vector3.right) > .999f,
            "unmirrored rune keeps the correct horizontal orientation");
        var cameraSide = new Vector3(4f, .3f, -2f);
        var angledRune = TranceAstralView.RuneFacing(Vector3.zero, cameraSide);
        check(Vector3.Dot(angledRune * Vector3.back, cameraSide.normalized) > .999f,
            "rune stays front-facing while the camera orbits the player");
        check(TranceFogWriting.Revealed(-1f) == 0f &&
            TranceFogWriting.Revealed(TranceFogWriting.RevealDelay) == 0f &&
            TranceFogWriting.Revealed(TranceFogWriting.RevealSeconds +
                TranceFogWriting.RevealDelay) == 1f &&
            TranceFogWriting.Revealed(.7f) > 0f &&
            TranceFogWriting.Revealed(.7f) < 1f,
            "fog writing has a noticeable 1.65s reveal after a brief hold");
        var drifting = TranceFogWriting.Drift(2.7f, .9f, 12f, 10f);
        var driftingLater = TranceFogWriting.Drift(5.1f, .9f, 12f, 10f);
        check(Mathf.Abs(drifting.x) <= 12f && Mathf.Abs(drifting.y) <= 10f &&
            (drifting - driftingLater).magnitude > 2f &&
            TranceFogWriting.ArrivalOffset(0f, 9f, -18f).y == -18f &&
            TranceFogWriting.ArrivalOffset(1f, 9f, -18f).sqrMagnitude < .001f,
            "writing visibly floats and slowly arrives from within the mist");
        check(TranceFogWriting.BodyInk.r < .2f &&
            TranceFogWriting.BodyInk.g < .3f &&
            TranceFogWriting.AccentInk.b < .3f,
            "dark ghost ink stays legible on a white fog background");
        check(Mathf.Abs(TranceFogClearingImage.RemainingOpacity(0f, 1f) - .34f) < .001f &&
            Mathf.Abs(TranceFogClearingImage.RemainingOpacity(2f, 1f) - 1f) < .001f &&
            Mathf.Abs(TranceFogClearingImage.RemainingOpacity(0f, 0f) - 1f) < .001f,
            "fog opening dims only the mist around writing and restores full opacity at rest");
        check(TrancePlayerFocus.DiveProgress(-1f) == 0f &&
            TrancePlayerFocus.DiveProgress(TrancePlayerFocus.DiveSeconds) == 1f,
            "astral camera smoothly dives from third-person position to the eyes");
        check(Mathf.Abs(TrancePlayerFocus.ExitCameraDepth(.9f, 0f) - 1f) < .0001f &&
            Mathf.Abs(TrancePlayerFocus.ExitCameraDepth(.9f, .9f)) < .0001f &&
            TrancePlayerFocus.ExitCameraDepth(.9f, .45f) > 0f &&
            TrancePlayerFocus.ExitCameraDepth(.9f, .45f) < 1f,
            "exit dive travels backward from the eyes to the third-person viewpoint");
        check(Mathf.Abs(TrancePlayerFocus.ExitCameraDepth(.35f, 0f) -
            TrancePlayerFocus.DiveProgress(.35f)) < .0001f &&
            TrancePlayerFocus.ExitCameraDepth(.35f, .9f) == 0f,
            "leaving during entry reverses from the actual partial camera position");
        check(TrancePlayerFocus.ExitWorldOpacity(.9f, 0f) == 0f &&
            TrancePlayerFocus.ExitWorldOpacity(.9f, .9f) == 1f &&
            TrancePlayerFocus.ExitWorldOpacity(.9f, .65f) >
            TrancePlayerFocus.ExitWorldOpacity(.9f, .25f) &&
            Mathf.Abs(TrancePlayerFocus.ExitWorldOpacity(.35f, 0f) -
                TrancePlayerFocus.WorldViewOpacity(.35f)) < .0001f,
            "exit image fades back in without an early-exit opacity jump");
        check(TranceAstralLayout.RuneArrival(0f, 0) == 0f &&
            TranceAstralLayout.RuneArrival(4f, 20) == 1f,
            "runes fly from the center and eventually reach their 3D destinations");
        check(TranceAstralLayout.RuneArrival(1.35f, 0) >
            TranceAstralLayout.RuneArrival(1.35f, 5),
            "rune release is staggered instead of simultaneous");
        check(TranceAstralLayout.RuneArrival(TrancePlayerFocus.DiveSeconds, 0) == 0f &&
            TranceAstralLayout.RuneArrival(
                TranceAstralLayout.RuneLaunchDelay + .01f, 0) > 0f,
            "rune flight begins only after the visible camera has entered the eyes");
        check(TrancePlayerFocus.WorldViewOpacity(0f) == 1f &&
            TrancePlayerFocus.WorldViewOpacity(.18f) == 1f &&
            TrancePlayerFocus.WorldViewOpacity(.52f) > 0f &&
            TrancePlayerFocus.WorldViewOpacity(.52f) < 1f &&
            TrancePlayerFocus.WorldViewOpacity(TrancePlayerFocus.DiveSeconds) == 0f,
            "real-world scene stays visible during the dive and fades out before runes disperse");
        check(TranceAstralBackdrop.Opacity(0f) < 1f &&
            TranceAstralBackdrop.Opacity(TranceAstralBackdrop.OpaqueAfterSeconds) == 1f &&
            TranceAstralBackdrop.Opacity(5f) == 1f,
            "astral fog becomes completely opaque and never reveals the HUD or world");

        var native = TrancePlayerFocus.TextureSize(1280, 720);
        check(native.x == 1280 && native.y == 720,
            "first-person rune render keeps standard resolution");
        var large = TrancePlayerFocus.TextureSize(3840, 2160);
        check(large.x == 1920 && large.y == 1080,
            "first-person rune render bounds texture memory at 4K");
        var ultrawide = TrancePlayerFocus.TextureSize(3440, 1440);
        check(ultrawide.x <= 1920 && ultrawide.y <= 1080
            && Mathf.Abs((float)ultrawide.x / ultrawide.y - 3440f / 1440) < .01f,
            "astral rune view preserves ultrawide aspect ratio");
        check(TrancePlayerFocus.TextureSize(0, 0) == Vector2Int.zero,
            "astral first-person rendering ignores invalid resolutions");
    }
}
