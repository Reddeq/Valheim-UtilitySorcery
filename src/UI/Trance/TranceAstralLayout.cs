using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.UI
{
    // Screen-space layout: nothing in this list is a world
    // object, an inventory item, a purchase command, or a network entity.
    internal enum TranceAstralKind { Mark, Ability, Modifier, Slot }

    internal sealed class TranceAstralNode
    {
        internal readonly TranceAstralKind Kind;
        internal readonly string Ability, Modifier;
        // Slot presentation only; do not conflate the assigned ability with
        // a rune's selection target (which must remain the slot ID).
        internal readonly string AssignedAbility;
        internal readonly int? Slot;
        internal readonly int SlotNumber;
        internal readonly string NameToken;
        internal readonly float Yaw, Pitch, Size;
        internal readonly bool Learned, Active;

        internal TranceAstralNode(TranceAstralKind kind, string ability, string modifier,
            int? slot, int slotNumber, string nameToken, float yaw, float pitch,
            float size, bool learned, bool active, string assignedAbility = null)
        {
            Kind = kind; Ability = ability; Modifier = modifier; Slot = slot;
            SlotNumber = slotNumber; NameToken = nameToken; Yaw = yaw; Pitch = pitch;
            Size = size; Learned = learned; Active = active;
            AssignedAbility = assignedAbility;
        }
    }

    internal static class TranceAstralLayout
    {
        internal const float VerticalFov = 73f;
        internal const float RuneFlightSeconds = 1.25f;
        internal const float RuneStaggerSeconds = .055f;
        // Let the visible camera enter the character before the seals emerge.
        internal const float RuneLaunchDelay = .96f;

        // Flight progress is stable across repeated state/localization renders.
        // Index-staggering keeps the seal constellation from popping in together.
        internal static float RuneArrival(float elapsed, int index)
        {
            float start = RuneLaunchDelay + Mathf.Max(0, index) * RuneStaggerSeconds;
            return Mathf.SmoothStep(0f, 1f,
                Mathf.Clamp01((elapsed - start) / RuneFlightSeconds));
        }

        internal static List<TranceAstralNode> Build(AbilityRegistry registry, PlayerSorceryData data)
        {
            var result = new List<TranceAstralNode>();
            result.Add(new TranceAstralNode(TranceAstralKind.Mark, null, null, null,
                0, null, 0, 22, 118, SorceryProgression.HasPermanentMark(data), true));

            int count = registry.OrderedIds.Count;
            for (int a = 0; a < count; ++a)
            {
                var id = registry.OrderedIds[a];
                if (!registry.TryGet(id, out var ability)) continue;
                var def = ability.Definition;
                // Four abilities per arc keeps growing registries readable.
                // Extra abilities use a lower row instead of crowding together.
                var location = AbilityLocation(a, count);
                var center = location.x;
                var learned = SorceryProgression.FindAbility(data, id) != null;
                var assigned = learned && data.slots.Exists(s => s.abilityId == id);
                result.Add(new TranceAstralNode(TranceAstralKind.Ability, id, null, null,
                    0, def.NameToken, center, location.y, 112, learned, assigned));

                var side = center <= 0 ? -1 : 1;
                for (int m = 0; m < def.Parameters.Count; ++m)
                {
                    var parameter = def.Parameters[m];
                    Vector2 offset = ModifierOffset(m, def.Parameters.Count, side);
                    bool known = SorceryProgression.ModifierLearned(data, id, parameter.Id);
                    bool enabled = known && SorceryProgression.Parameter(data, id, parameter.Id);
                    result.Add(new TranceAstralNode(TranceAstralKind.Modifier, id,
                        parameter.Id, null, 0, parameter.NameToken, center + offset.x,
                        4 + offset.y, 70, known, enabled));
                }
            }

            for (int i = 0; i < SorceryProgression.MaximumSlots; ++i)
            {
                bool unlocked = i < data.slots.Count;
                var slot = unlocked ? data.slots[i] : null;
                int visualId = unlocked ? slot.id : -(i + 1);
                result.Add(new TranceAstralNode(TranceAstralKind.Slot, null, null,
                    visualId, i + 1, null, (i - 1) * 13, -28, 67, unlocked,
                    unlocked && slot.id == data.activeSlot,
                    unlocked ? slot.abilityId : null));
            }
            return result;
        }

        // A filled slot displays the assigned ability's actual rune. Empty
        // and locked slots retain their base rune/lock overlay. Selection must
        // continue to use node.Slot, never this presentation-only ability id.
        internal static string SlotRuneAbility(TranceAstralNode node) =>
            node != null && node.Kind == TranceAstralKind.Slot && node.Learned &&
            !string.IsNullOrEmpty(node.AssignedAbility) ? node.AssignedAbility : null;

        internal static Vector2 AbilityLocation(int index, int total)
        {
            const int perRow = 4;
            if (total <= 0 || index < 0 || index >= total) return Vector2.zero;
            int row = index / perRow;
            int first = row * perRow;
            int countInRow = Mathf.Min(perRow, total - first);
            int column = index - first;
            if (total == 1) return new Vector2(-16f, 4f);
            if (countInRow == 1) return new Vector2(0f, 4f - 17f * row);
            // Keep the root constellation compact while retaining a separate
            // dock, readable gaps and the existing expanded child orbits.
            float spread = countInRow == 2 ? 20f :
                countInRow == 3 ? 32f : 44f;
            return new Vector2(Mathf.Lerp(-spread, spread,
                (float)column / (countInRow - 1)), 4f - 17f * row);
        }

        // Only these top-level entries are visible when a trance begins.
        // The hierarchy is derived from ability definitions, so newly registered
        // abilities automatically become top-level runes without manual layout.
        internal static bool IsRoot(TranceAstralNode node) =>
            node != null && (node.Kind == TranceAstralKind.Mark ||
                node.Kind == TranceAstralKind.Ability);

        internal static string RootKey(TranceAstralNode node) =>
            node == null ? null : node.Kind == TranceAstralKind.Mark ? "@mark" :
                node.Kind == TranceAstralKind.Ability ? node.Ability : null;

        internal static bool IsChildOf(TranceAstralNode child, TranceAstralNode parent)
        {
            if (child == null || !IsRoot(parent)) return false;
            if (parent.Kind == TranceAstralKind.Mark)
                return child.Kind == TranceAstralKind.Slot;
            return child.Kind == TranceAstralKind.Modifier &&
                child.Ability == parent.Ability;
        }

        internal static Vector3 ChildOffset(int index, int count, bool slot)
        {
            if (slot)
                return new Vector3((index - (count - 1) * .5f) * .85f,
                    -.74f, .36f);
            // Expand the modifier orbit so each child reads as a separate
            // floating rune, not a badge attached to the parent. Push the
            // children back slightly and bias them down for safe top margins.
            float angle = (index + .5f) * Mathf.PI * 2f / Mathf.Max(1, count);
            return new Vector3(Mathf.Sin(angle) * 1.40f,
                Mathf.Cos(angle) * .90f - .35f, .72f);
        }

        internal const float ChildFlightSeconds = .55f;
        internal static float ChildArrival(float elapsed, int ordinal)
        {
            var start = .1f + Mathf.Max(ordinal, 0) * .085f;
            return Mathf.SmoothStep(0f, 1f,
                Mathf.Clamp01((elapsed - start) / ChildFlightSeconds));
        }

        // A gentle pulse for equipped modifiers; independent of ordinary
        // selection and learned status. Disabled links stay noticeably dim.
        internal static float ThreadBrightness(bool enabled, float time, int index)
        {
            if (!enabled) return .22f;
            return .84f + .12f * Mathf.Sin(time * 2.15f + index * .67f);
        }

        // Screen-facing arc with a slow, slightly uneven wave. Both ends stay
        // pinned to the runes, even while the active strand visibly breathes.
        internal static float ThreadOffset(float t, float time, int index, bool active)
        {
            float phase = index * 1.31f;
            float drift = .033f * Mathf.Sin(time * .86f + phase) +
                .026f * Mathf.Sin(time * 1.57f + phase + t * 6.6f);
            return Mathf.Sin(Mathf.PI * Mathf.Clamp01(t)) *
                ((active ? .145f : .065f) + drift);
        }

        internal static Vector2 ModifierOffset(int index, int count, int side)
        {
            // The original two-ability constellation has four satellites around
            // each large rune. Do not assume fixed IDs or their registration order.
            if (count == 4)
            {
                switch (index)
                {
                    case 0: return new Vector2(side * 16f, 13f);
                    case 1: return new Vector2(side * 18f, -12f);
                    case 2: return new Vector2(-side * 4f, -23f);
                    default: return new Vector2(-side * 16f, -12f);
                }
            }
            var angle = 2f * Mathf.PI * index / Mathf.Max(1, count);
            return new Vector2(16f * Mathf.Cos(angle), 18f * Mathf.Sin(angle));
        }

        // A camera-independent perspective projection onto a topmost UI canvas:
        // occluding world geometry, fog and physics cannot hide or select nodes.
        internal static Vector2 Project(float yaw, float pitch, float lookYaw,
            float lookPitch, float width, float height, out float depth)
        {
            var delta = (yaw - lookYaw) * Mathf.Deg2Rad;
            var rise = pitch * Mathf.Deg2Rad;
            var look = lookPitch * Mathf.Deg2Rad;
            var horizontal = Mathf.Sin(delta) * Mathf.Cos(rise);
            var forward = Mathf.Cos(delta) * Mathf.Cos(rise);
            var vertical = Mathf.Sin(rise) * Mathf.Cos(look) - forward * Mathf.Sin(look);
            depth = Mathf.Sin(rise) * Mathf.Sin(look) + forward * Mathf.Cos(look);
            if (depth <= 0.05f || width <= 0 || height <= 0)
                return new Vector2(float.MaxValue, float.MaxValue);
            var factor = 0.5f * height / Mathf.Tan(VerticalFov * 0.5f * Mathf.Deg2Rad);
            return new Vector2(factor * horizontal / depth, factor * vertical / depth);
        }

    }
}
