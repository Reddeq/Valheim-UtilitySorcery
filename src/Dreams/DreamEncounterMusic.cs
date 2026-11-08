using System;
using System.Collections.Generic;
using System.Linq;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamEncounterMusic
    {
        // Installed Music_Haldor prefab -> Black Forest - Haldor.wav. Borrow the
        // native asset without instantiating its independent MusicLocation source.
        internal const string HaldorClipId = "bcbb47abc5cf48036909bff5c2eac5f8";
        internal const string CampfireFile = "Audio/dream_campfire_harp.wav";
        private static readonly Dictionary<DreamEncounterKind, string> Tracks = new Dictionary<DreamEncounterKind, string>
        {
            [DreamEncounterKind.Merchant] = HaldorClipId,
            [DreamEncounterKind.Craftsman] = HaldorClipId,
            [DreamEncounterKind.Campfire] = CampfireFile
        };
        internal static IEnumerable<string> Assets => Tracks.Values.Where(asset => asset != CampfireFile).Distinct(StringComparer.Ordinal);
        internal static string Asset(DreamEncounterKind kind) => Tracks.TryGetValue(kind, out var asset) ? asset : null;
    }
}
