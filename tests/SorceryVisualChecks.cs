using System;
using System.IO;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Equipment;
using UnityEngine;

internal static class SorceryVisualChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var violet = new Color(164f / 255f, 117f / 255f, 1f);
        var blue = new Color(85f / 255f, 207f / 255f, 1f);
        var state = new MarkVisualController();
        state.Select(violet, 1f);
        state.Select(blue, 2f);
        var before = state.Color(2.1f);
        state.Select(violet, 2.1f);
        check(Near(before, state.Color(2.1f)), "rapid switch continues from the current interpolated colour");
        check(Near(state.Color(2.4f), violet), "rapid switch settles on the latest ability");
        state.Hold(true, 3f);
        state.Flash(Color.white, 3.2f);
        state.Error(3.2f);
        check(Near(state.Color(3.2f), new Color(1f, 1f/3f, 1f/3f)), "error takes priority over activation and hold");
        state.Error(3.3f);
        state.Select(blue, 3.4f);
        check(Near(state.Color(3.7f), blue), "repeated errors do not stack or restore a stale selection");
        check(state.Brightness(5.8f, 2f) > 1.8f, "cosmetic error does not cancel holding brightness");
        check(state.Brightness(100000f, 2f) <= 2f, "long holds have a bounded brightness");
        var brightness = state.Brightness(6f, 2f);
        state.Hold(false, 6f, 2f);
        check(Math.Abs(state.Brightness(6f, 2f) - brightness) < 0.001f, "release starts without a brightness jump");
        check(Math.Abs(state.Brightness(6.3f, 2f) - 1f) < 0.001f, "release restores base brightness");
        var other = new MarkVisualController(); other.Select(violet, 7f);
        check(Near(other.Color(7f), violet), "different players have independent error timelines");
        foreach (var name in new[] { "error.wav", "rune_change.wav" })
        {
            using (var stream = typeof(WavPcm16).Assembly.GetManifestResourceStream("ReddeqsUtilitySorcery.Assets." + name))
            {
                if (stream == null) continue; // Optional assets may be absent in another checkout.
                using (var buffer = new MemoryStream())
                {
                    stream.CopyTo(buffer); var pcm = WavPcm16.Decode(buffer.ToArray());
                    check(pcm.Samples.Length > 0 && pcm.SampleRate > 0, "provided " + name + " decodes through the production decoder");
                }
            }
        }
    }
    private static bool Near(Color a, Color b) => Math.Abs(a.r-b.r) + Math.Abs(a.g-b.g) + Math.Abs(a.b-b.b) < 0.001f;
}
