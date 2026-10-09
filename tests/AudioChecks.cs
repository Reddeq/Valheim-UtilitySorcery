using System;
using System.IO;
using System.Text;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

internal static class AudioChecks
{
    internal static void Run(Action<bool, string> check)
    {
        byte[] embedded;
        using (var stream = typeof(ModConstants).Assembly.GetManifestResourceStream(ModConstants.BlinkSoundResource))
        using (var memory = new MemoryStream())
        {
            check(stream != null, "Blink WAV exists in the actual mod DLL");
            stream.CopyTo(memory);
            embedded = memory.ToArray();
        }
        var decoded = WavPcm16.Decode(embedded);
        check(decoded.Channels == 1 && decoded.SampleRate == 44100 && decoded.Samples.Length == 40512,
            "embedded Blink WAV decodes as 44100 Hz mono with original frame count");
        check(Array.TrueForAll(decoded.Samples, sample => !float.IsNaN(sample) && sample >= -1f && sample <= 1f),
            "embedded Blink samples are finite normalized PCM");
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

        check(BlinkSoundValidation.Accept(10, 10, new Vector3(0, 0, 0), new Vector3(20, 0, 0), 20),
            "owner sound accepts preserved origin after teleport");
        check(!BlinkSoundValidation.Accept(11, 10, default, default, 20), "sound rejects another character sender");
        check(!BlinkSoundValidation.Accept(0, 0, default, default, 20), "sound rejects zero sender");
        check(!BlinkSoundValidation.Accept(10, 10, new Vector3(float.NaN, 0, 0), default, 20),
            "sound rejects non-finite origin");
        check(!BlinkSoundValidation.Accept(10, 10, new Vector3(1000, 0, 0), default, 20),
            "sound rejects implausibly remote origin");
        check(!BlinkSoundValidation.Accept(10, 10, default, default, float.PositiveInfinity),
            "sound rejects non-finite configured range");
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
