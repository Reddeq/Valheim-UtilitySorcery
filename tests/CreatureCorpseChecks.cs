using System;
using System.IO;
using System.Linq;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.CreatureModifiers;
using UnityEngine;

internal static class CreatureCorpseChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(CreatureCorpsePresentation.IsVanillaPuff("vfx_corpse_destruction_small")
            && CreatureCorpsePresentation.IsVanillaPuff("vfx_corpse_destruction_medium")
            && CreatureCorpsePresentation.IsVanillaPuff("VFX_corpse_destruction_large")
            && CreatureCorpsePresentation.IsVanillaPuff("sfx_corpse_destruction"),
            "vanilla corpse puff family recognized independent of size and casing");
        check(!CreatureCorpsePresentation.IsVanillaPuff("vfx_lootspawn")
            && !CreatureCorpsePresentation.IsVanillaPuff("vfx_corpse_modded")
            && !CreatureCorpsePresentation.IsVanillaPuff(null),
            "loot and unrelated corpse effects are not replaced");
        int shifted = (int)CreatureModifier.Shifted;
        check(CreatureCorpsePresentation.AcceptReceipt(1L, 1L, shifted, Vector3.one, Vector3.zero)
            && !CreatureCorpsePresentation.AcceptReceipt(2L, 1L, shifted, Vector3.one, Vector3.zero)
            && !CreatureCorpsePresentation.AcceptReceipt(1L, 1L, 0, Vector3.one, Vector3.zero)
            && !CreatureCorpsePresentation.AcceptReceipt(1L, 1L, shifted, new Vector3(float.NaN, 0f, 0f), Vector3.zero)
            && !CreatureCorpsePresentation.AcceptReceipt(1L, 1L, shifted, new Vector3(100f, 0f, 0f), Vector3.zero),
            "cosmetic corpse receipt rejects unowned, ordinary, nonfinite and far events");

        using var stream = typeof(CreatureCorpsePresentation).Assembly.GetManifestResourceStream(SorceryAssets.Audio.TranceAmbient);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var pcm = WavPcm16.Decode(bytes.ToArray());
        var excerpt = CreatureCorpsePresentation.WhisperExcerpt(pcm);
        int expected = (int)Math.Round(pcm.SampleRate * CreatureCorpsePresentation.WhisperSeconds) * pcm.Channels;
        check(excerpt.Length == expected && excerpt.Take(pcm.Channels).All(x => x == 0f)
            && excerpt.Skip(excerpt.Length - pcm.Channels).All(x => x == 0f)
            && excerpt.All(x => !float.IsNaN(x) && !float.IsInfinity(x) && Math.Abs(x) <= 1f)
            && excerpt.Any(x => Math.Abs(x) > .05f),
            "1.8 s actual whisper excerpt has smooth boundaries, audible signal and no clipping");
    }
}
