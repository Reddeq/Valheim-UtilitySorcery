using System;
using System.IO;
using System.Linq;
using System.Text;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

internal static class AudioChecks
{
    internal static void Run(Action<bool, string> check)
    {
        byte[] embedded;
        using (var stream = typeof(ModConstants).Assembly.GetManifestResourceStream(SorceryAssets.Audio.Shift))
        using (var memory = new MemoryStream())
        {
            check(stream != null, "Shift WAV exists in the actual mod DLL");
            stream.CopyTo(memory);
            embedded = memory.ToArray();
        }
        var decoded = WavPcm16.Decode(embedded);
        check(decoded.Channels == 1 && decoded.SampleRate == 44100 && decoded.Samples.Length == 40512,
            "embedded Shift WAV decodes as 44100 Hz mono with original frame count");
        check(Array.TrueForAll(decoded.Samples, sample => !float.IsNaN(sample) && sample >= -1f && sample <= 1f),
            "embedded Shift samples are finite normalized PCM");
        var extremes = WavPcm16.Decode(MakeWave());
        check(extremes.Samples.Length == 3 && extremes.Samples[0] == -1f && extremes.Samples[1] == 0f
            && extremes.Samples[2] == 32767f / 32768f, "PCM16 signs, scale and odd unknown chunk padding decode correctly");
        check(Rejected(new byte[12]), "invalid WAV header is rejected");
        var truncated = new byte[embedded.Length - 1];
        Array.Copy(embedded, truncated, truncated.Length);
        check(Rejected(truncated), "truncated WAV is rejected");
        check(Rejected(MakeWave(format: 3)), "non-PCM WAV is rejected");
        check(Rejected(MakeWave(bits: 8)), "non-16-bit WAV is rejected");
        check(Rejected(MakeWave(includeData: false)), "WAV without sample data is rejected");
        TelekinesisAssets(check);
        ClairvoyanceAssetsAndTransitions(check);
        PlayerShiftGain(check);

        check(ShiftSoundValidation.Accept(10, 10, new Vector3(0, 0, 0), new Vector3(20, 0, 0), 20),
            "owner sound accepts preserved origin after teleport");
        check(!ShiftSoundValidation.Accept(11, 10, default, default, 20), "sound rejects another character sender");
        check(!ShiftSoundValidation.Accept(0, 0, default, default, 20), "sound rejects zero sender");
        check(!ShiftSoundValidation.Accept(10, 10, new Vector3(float.NaN, 0, 0), default, 20),
            "sound rejects non-finite origin");
        check(!ShiftSoundValidation.Accept(10, 10, new Vector3(1000, 0, 0), default, 20),
            "sound rejects implausibly remote origin");
        check(!ShiftSoundValidation.Accept(10, 10, default, default, float.PositiveInfinity),
            "sound rejects non-finite configured range");
    }

    internal static void PlayerShiftGain(Action<bool, string> check)
    {
        foreach (var resource in new[] { SorceryAssets.Audio.Shift, "ReddeqsUtilitySorcery.Assets.shift_rustle.wav" })
        {
            using var input = typeof(ShiftAudioSystem).Assembly.GetManifestResourceStream(resource);
            using var bytes = new MemoryStream();
            input.CopyTo(bytes);
            var samples = WavPcm16.Decode(bytes.ToArray()).Samples;
            var boosted = (float[])samples.Clone();
            ShiftAudioSystem.ApplyPlayerShiftGain(boosted);
            check(boosted.Zip(samples, (gain, original) => gain == original * 1.5f && Math.Abs(gain) < 1f).All(match => match),
                "player Shift raises every sample by 50 percent without clipping: " + resource);
        }
        var loud = new[] { -1f, 0.25f, 0f, 0.85f };
        ShiftAudioSystem.ApplyPlayerShiftGain(loud);
        check(loud.SequenceEqual(new[] { -1f, 0.25f, 0f, 0.85f }), "hot Shift recordings keep their waveform instead of hard clipping");
    }

    private static void ClairvoyanceAssetsAndTransitions(Action<bool, string> check)
    {
        foreach (var resource in new[] { SorceryAssets.Audio.ClairvoyanceActivate, SorceryAssets.Audio.ClairvoyanceDeactivate })
        {
            using var stream = typeof(ModConstants).Assembly.GetManifestResourceStream(resource);
            check(stream != null, "Clairvoyance transition WAV is embedded: " + resource);
            if (stream == null) continue;
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            var pcm = WavPcm16.Decode(bytes.ToArray());
            check(pcm.SampleRate == 44100 && pcm.Channels == 2 && pcm.Samples.Any(sample => Math.Abs(sample) > .001f),
                "Clairvoyance transition is audible PCM16 stereo 44100 Hz: " + resource);
        }
        var state = new AbilitySfxState();
        var ability = AbilityIds.Clairvoyance;
        check(state.Receive(AbilityEffectKind.Deactivated, ability, Guid.Empty) == SfxCommand.None, "Inactive Clairvoyance is silent on cleanup");
        check(state.Receive(AbilityEffectKind.Activated, ability, Guid.Empty) == SfxCommand.ClairvoyanceActivate, "Clairvoyance activation has its own SFX");
        check(state.Receive(AbilityEffectKind.Activated, ability, Guid.Empty) == SfxCommand.None, "Duplicate activation is silent");
        check(state.Receive(AbilityEffectKind.Deactivated, ability, Guid.Empty) == SfxCommand.ClairvoyanceDeactivate, "Clairvoyance deactivation has its own SFX");
        check(state.Receive(AbilityEffectKind.Deactivated, ability, Guid.Empty) == SfxCommand.None, "Duplicate deactivation is silent");
        check(state.Receive(AbilityEffectKind.Failed, ability, Guid.Empty) == SfxCommand.Feedback, "Failed Clairvoyance cast retains error feedback");
        check(state.Receive(AbilityEffectKind.Activated, AbilityIds.Telekinesis, Guid.Empty) == SfxCommand.None, "Other abilities do not use Clairvoyance audio");
        check(state.Receive(AbilityEffectKind.Activated, ability, Guid.Empty) == SfxCommand.ClairvoyanceActivate, "Clairvoyance can reactivate");
        state.Clear();
        check(state.Receive(AbilityEffectKind.Deactivated, ability, Guid.Empty) == SfxCommand.None, "Player reset clears Clairvoyance receipt");
    }

    private static void TelekinesisAssets(Action<bool,string> check)
    {
        var resources = new[] { SorceryAssets.Audio.TelekinesisLoop, SorceryAssets.Audio.Impulse,
            SorceryAssets.Audio.Recall, SorceryAssets.Audio.RecallCatch };
        foreach (var resource in resources)
        {
            using (var stream = typeof(ModConstants).Assembly.GetManifestResourceStream(resource))
            using (var memory = new MemoryStream())
            {
                check(stream != null, "Telekinesis SFX embedded: " + resource);
                stream.CopyTo(memory);
                var bytes = memory.ToArray();
                var pcm = WavPcm16.Decode(bytes);
                check(pcm.SampleRate == 44100 && pcm.Channels == 2 && bytes[34] == 16 && bytes[35] == 0,
                    "Telekinesis SFX is PCM16 stereo 44100 Hz: " + resource);
                var peak = 0f;
                foreach (var sample in pcm.Samples)
                {
                    if (float.IsNaN(sample) || float.IsInfinity(sample)) throw new Exception("Nonfinite PCM: " + resource);
                    peak = Math.Max(peak,Math.Abs(sample));
                }
                check(peak > 0.001f && peak < 0.999f, "Telekinesis SFX has signal, headroom and no clipped samples: " + resource);
                if (resource == SorceryAssets.Audio.RecallCatch)
                    check(pcm.Samples.Length/pcm.Channels == 19404, "Recall catch contains one 0.44-second variation, not the 110-second collection");
                if (resource == SorceryAssets.Audio.TelekinesisLoop)
                {
                    var steps = new float[pcm.Samples.Length-pcm.Channels];
                    for (var i = 0; i < steps.Length; i++) steps[i] = Math.Abs(pcm.Samples[i+pcm.Channels]-pcm.Samples[i]);
                    Array.Sort(steps);
                    var seam = Math.Max(Math.Abs(pcm.Samples[0]-pcm.Samples[pcm.Samples.Length-2]),
                        Math.Abs(pcm.Samples[1]-pcm.Samples[pcm.Samples.Length-1]));
                    check(seam <= steps[(int)(steps.Length*0.99)], "hold loop seam is smaller than ordinary 99th-percentile adjacent sample steps");
                }
            }
        }
        var names = typeof(ModConstants).Assembly.GetManifestResourceNames();
        check(Array.FindAll(names,n=>n==SorceryAssets.Audio.Impulse).Length == 1,
            "one physical Impulse resource serves ordinary throw, Quick Throw and modifier");
        check(!Array.Exists(names,n=>n==SorceryAssets.Audio.TelekinesisThrow || n==SorceryAssets.Audio.TelekinesisGrab),
            "old throw and grab recordings are not embedded alongside the supplied SFX");
    }

    private static bool Rejected(byte[] bytes)
    {
        try { WavPcm16.Decode(bytes); return false; }
        catch (InvalidDataException) { return true; }
    }

    private static byte[] MakeWave(ushort format = 1, ushort bits = 16, bool includeData = true)
    {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(0u);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16u);
            writer.Write(format);
            writer.Write((ushort)1);
            writer.Write(44100u);
            writer.Write(88200u);
            writer.Write((ushort)2);
            writer.Write(bits);
            writer.Write(Encoding.ASCII.GetBytes("JUNK"));
            writer.Write(1u);
            writer.Write((byte)123);
            writer.Write((byte)0);
            if (includeData)
            {
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(6u);
                writer.Write(short.MinValue);
                writer.Write((short)0);
                writer.Write(short.MaxValue);
            }
            stream.Position = 4;
            writer.Write((uint)(stream.Length - 8));
            return stream.ToArray();
        }
    }
}
