using System;

namespace ReddeqsUtilitySorcery.UI
{
    // Design-space calculations are independent of Unity and preserve circular geometry.
    internal static class TranceLayout
    {
        internal const float Width = 1500, Height = 900;
        internal const float InfoDetailsTop = 350;
        internal const float InfoFragmentHeaderWidth = 300, InfoFragmentIconSize = 32, InfoFragmentGap = 8, InfoFragmentTextWidth = 260;
        // Bottom-aligned actions stay clear of Close; a fourth modifier action reduces only the viewport.
        internal static float InfoActionY(int index, int count) => -341 + (count - 1 - index) * 51;
        internal static float InfoNoticeY(int count) => InfoActionY(0, Math.Max(3, count)) + 58;
        internal static float InfoDetailsHeight(int count) => InfoDetailsTop - (InfoNoticeY(count) + 40);
        internal const float SealSize = 256, SlotSize = 72, SlotOrbit = 52;
        internal const float SelectionPadding = 13, HoverGrowth = 0.035f;
        // The carved PNG has transparent margins. Attach to its painted outer stroke,
        // and keep slot borders within the innermost stroke, including hover growth.
        internal const float SealOuterRadius = SealSize * 485 / 1024;
        internal const float SealInnerRadius = SealSize * 388 / 1024;
        internal static double Scale(double width, double height) => Math.Min(width / Width, height / Height);
        internal static double Radius(int abilities, int modifiers = 0)
        {
            var arc = ModifierExtent(modifiers);
            return Math.Max(Math.Max(245, abilities * 75), abilities > 1 ? (arc + 48) / Math.Sin(Math.PI / abilities) : 245);
        }
        internal static int ModifierExtent(int count) => (count >= 5 ? 140 : 112) + Math.Max(0, (count - 1) / 5) * 88;
        internal static double Angle(int index, int count) => Math.PI / 2 + index * Math.PI * 2 / Math.Max(1, count);
        internal static void Point(double angle, double radius, out float x, out float y)
        { x = (float)(Math.Cos(angle) * radius); y = (float)(Math.Sin(angle) * radius); }
        internal static void Modifier(int index, int count, double branchAngle, out float x, out float y)
        {
            // Five readable buttons per outward arc; overflow gets a further arc.
            var ring = index / 5;
            var inRing = Math.Min(5, count - ring * 5);
            var angle = branchAngle + (inRing == 1 ? 0 : (index % 5 / (double)(inRing - 1) - 0.5) * 2.3);
            Point(angle, (count >= 5 ? 140 : 112) + ring * 88, out x, out y);
        }
        internal static void Slot(int index, int count, out float x, out float y) =>
            Point(Angle(index, count), count <= 1 ? 0 : SlotOrbit, out x, out y);
    }
}
