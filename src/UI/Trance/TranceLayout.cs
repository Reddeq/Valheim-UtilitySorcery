using System;

namespace ReddeqsUtilitySorcery.UI
{
    // Layout of the progression text and fixed actions in the 2.5D view.
    internal static class TranceLayout
    {
        internal const float InfoDetailsTop = 350;
        internal const float InfoFragmentHeaderWidth = 300;
        internal const float InfoFragmentIconSize = 32;
        internal const float InfoFragmentGap = 8;
        internal const float InfoFragmentTextWidth = 260;
        // Bottom-aligned actions stay accessible while descriptions scroll.
        internal static float InfoActionY(int index, int count) =>
            -341 + (count - 1 - index) * 51;
        internal static float InfoNoticeY(int count) =>
            InfoActionY(0, Math.Max(3, count)) + 58;
        internal static float InfoDetailsHeight(int count) =>
            InfoDetailsTop - (InfoNoticeY(count) + 40);
    }
}
