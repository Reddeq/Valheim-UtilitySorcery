using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.UI
{
    internal static class TranceSlotFan
    {
        // Zero means this saved ID cannot be filled by the empty-slot picker.
        internal static int Number(PlayerSorceryData data, int id)
        {
            if (data == null || id <= 0) return 0;
            for (int i = 0; i < data.slots.Count; i++)
                if (data.slots[i].id == id)
                    return data.slots[i].abilityId == null ? i + 1 : 0;
            return 0;
        }

        internal static bool CanOpen(AbilityRegistry registry, PlayerSorceryData data,
            int id, string fromAbility = null)
        {
            if (fromAbility != null || Number(data, id) == 0) return false;
            foreach (var key in registry.OrderedIds)
                if (SorceryProgression.FindAbility(data, key) != null) return true;
            return false;
        }

        internal static float Scale(Vector2 size, int count)
        {
            float half = size.x * .5f + TranceAstral2DLayout.FieldCenter(size);
            float edge = 178f * .85f * TranceAstral2DLayout.Scale(size) + 25f;
            float fit = Mathf.Max(0f, half - edge - 8f) / (44f * Mathf.Max(0, count - 1) + 34f);
            return Mathf.Min(Mathf.Min(1f, size.y / 960f), fit);
        }

        internal static Vector2 Offset(int index, int count, float scale, float progress)
        {
            float column = index - (count - 1) * .5f;
            float arc = count > 1 ? 2f * column / (count - 1) : 0f;
            float drop = Mathf.Max(46f + 34f * scale, 104f * scale);
            return new Vector2(88f * column * scale, -drop - 12f * scale * (1f - arc * arc))
                * Mathf.Clamp01(progress);
        }

        internal static bool IsChoice(TranceAstralNode node) =>
            node != null && node.Kind == TranceAstralKind.Ability && node.Learned;

        internal static float Travel(float elapsed) =>
            Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / .20f));

        // Keep a repeat on the original slot edge safe even while the anchor is drifting.
        internal static bool CanPick(float elapsed, float pixelsMoved) =>
            !TranceAstral2DView.IsDoubleClick(elapsed, pixelsMoved, pixelsMoved <= 8f);


        internal static bool Hit(Vector2 delta, float scale, float elapsed)
        {
            float radius = 34f * scale;
            return radius > 0f && Travel(elapsed) >= .84f && delta.sqrMagnitude <= radius * radius;
        }
    }
}
