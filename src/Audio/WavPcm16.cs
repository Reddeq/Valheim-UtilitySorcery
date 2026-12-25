using System;
using System.IO;
using System.Text;

namespace ReddeqsUtilitySorcery.Audio
{
    public sealed class Pcm16AudioData
    {
        public float[] Samples { get; }
        public int Channels { get; }
        public int SampleRate { get; }
        internal Pcm16AudioData(float[] samples, int channels, int rate)
        { Samples = samples; Channels = channels; SampleRate = rate; }
    }

    // Retain the existing public decoder/type names; samples are normalized floats for both PCM16 and PCM24.
    public static class WavPcm16
    {
        public static Pcm16AudioData Decode(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            using (var reader = new BinaryReader(new MemoryStream(bytes), Encoding.ASCII))
            {
                if (bytes.Length < 12 || FourCC(reader) != "RIFF") throw new InvalidDataException("Missing RIFF header.");
                long end = 8L + reader.ReadUInt32();
                if (end > bytes.Length || end < 12 || FourCC(reader) != "WAVE")
                    throw new InvalidDataException("Invalid WAVE container.");
                int channels = 0, rate = 0, align = 0, bytesPerSample = 0;
                byte[] data = null;
                var foundFormat = false;
                while (reader.BaseStream.Position + 8 <= end)
                {
                    var id = FourCC(reader);
                    var length = reader.ReadUInt32();
                    long next = reader.BaseStream.Position + length;
                    if (next > end) throw new InvalidDataException("Truncated WAV chunk.");
                    if (id == "fmt ")
                    {
                        if (length < 16 || reader.ReadUInt16() != 1)
                            throw new InvalidDataException("Only uncompressed PCM WAV is supported.");
                        channels = reader.ReadUInt16();
                        var sampleRate = reader.ReadUInt32();
                        var byteRate = reader.ReadUInt32();
                        align = reader.ReadUInt16();
                        var bits = reader.ReadUInt16();
                        bytesPerSample = bits / 8;
                        if (channels < 1 || channels > 2 || sampleRate < 8000 || sampleRate > 192000
                            || (bits != 16 && bits != 24) || align != channels * bytesPerSample || byteRate != sampleRate * align)
                            throw new InvalidDataException("Unsupported PCM16/PCM24 format.");
                        rate = (int)sampleRate;
                        foundFormat = true;
                    }
                    else if (id == "data")
                    {
                        if (length > int.MaxValue) throw new InvalidDataException("WAV data is too large.");
                        data = reader.ReadBytes((int)length);
                    }
                    reader.BaseStream.Position = next + (length & 1);
                    if (reader.BaseStream.Position > end) throw new InvalidDataException("Missing WAV chunk padding.");
                }
                if (!foundFormat || data == null || data.Length == 0 || data.Length % align != 0)
                    throw new InvalidDataException("Missing or misaligned PCM16 samples.");
                var samples = new float[data.Length / bytesPerSample];
                for (var i = 0; i < samples.Length; ++i)
                {
                    var offset = i * bytesPerSample;
                    if (bytesPerSample == 2) samples[i] = (short)(data[offset] | data[offset + 1] << 8) / 32768f;
                    else
                    {
                        var value = data[offset] | data[offset + 1] << 8 | data[offset + 2] << 16;
                        samples[i] = (value << 8 >> 8) / 8388608f;
                    }
                }
                return new Pcm16AudioData(samples, channels, rate);
            }
        }

        private static string FourCC(BinaryReader reader) => Encoding.ASCII.GetString(reader.ReadBytes(4));
    }
}
