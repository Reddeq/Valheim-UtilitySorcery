using System;
using System.Globalization;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // One atomic cosmetic snapshot in the owner's character ZDO. Never
    // contains damage, concentration, inventory state or a pair receipt.
    internal readonly struct EntanglementVisualFrame
    {
        private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
        internal const int MaximumLength = 512;
        internal static readonly long Lifetime = TimeSpan.FromSeconds(2).Ticks;
        internal readonly Guid Operation;
        internal readonly string Prefab, Clip;
        internal readonly long Stamp;
        internal readonly float Time, Merge, Yaw;
        internal EntanglementVisualFrame(Guid operation, string prefab, string clip, long stamp,
            float time, float merge, float yaw)
        { Operation = operation; Prefab = prefab; Clip = clip; Stamp = stamp; Time = time; Merge = merge; Yaw = yaw; }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Name(string value) => !string.IsNullOrWhiteSpace(value)
            && value.Length <= 128 && value.IndexOf('|') < 0;
        internal bool Valid => Operation != Guid.Empty && Name(Prefab) && Name(Clip)
            && Stamp > 0 && Finite(Time) && Time >= 0f && Time <= 12f
            && Finite(Merge) && Merge >= 0f && Merge <= 1f
            && Finite(Yaw) && Yaw >= 0f && Yaw <= 360f;
        internal bool Fresh(long now) => Valid && now > 0
            && (Stamp <= now ? now - Stamp <= Lifetime : Stamp - now <= Lifetime);
        internal string Encode() => !Valid ? "" : string.Join("|", Operation.ToString("N"), Prefab, Clip,
            Stamp.ToString(Culture), Time.ToString("R", Culture), Merge.ToString("R", Culture), Yaw.ToString("R", Culture));
        internal static bool TryDecode(string raw, out EntanglementVisualFrame frame)
        {
            frame = default;
            if (string.IsNullOrEmpty(raw) || raw.Length > MaximumLength) return false;
            var parts = raw.Split('|');
            if (parts.Length != 7 || !Guid.TryParseExact(parts[0], "N", out var id)
                || !long.TryParse(parts[3], NumberStyles.Integer, Culture, out var stamp)
                || !float.TryParse(parts[4], NumberStyles.Float, Culture, out var time)
                || !float.TryParse(parts[5], NumberStyles.Float, Culture, out var merge)
                || !float.TryParse(parts[6], NumberStyles.Float, Culture, out var yaw)) return false;
            frame = new EntanglementVisualFrame(id, parts[1], parts[2], stamp, time, merge, yaw);
            return frame.Valid;
        }
    }
}
