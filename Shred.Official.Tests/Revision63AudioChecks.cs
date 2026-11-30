using System.Buffers.Binary;
using System.Security.Cryptography;
using ManagedBass;
using osu.Game.Rulesets.Shred;

internal static class Revision63AudioChecks
{
    public static byte[] Pcm(byte[] wav) => chunk(wav, "data"u8);

    private static byte[] chunk(byte[] wav, ReadOnlySpan<byte> id)
    {
        for (int offset = 12; offset + 8 <= wav.Length;)
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(offset + 4));
            if (wav.AsSpan(offset, 4).SequenceEqual(id))
                return wav.AsSpan(offset + 8, size).ToArray();
            offset += 8 + size + (size & 1);
        }
        throw new Exception("Missing WAV chunk");
    }

    // The attachments stay byte-for-byte in the DLL. BASS can decode 24-bit
    // files to its ordinary 16-bit sample format; compare at that precision.
    public static bool MatchesDecoded(byte[] wav, byte[] decoded, BassFlags flags)
    {
        byte[] pcm = Pcm(wav);
        int bits = BinaryPrimitives.ReadInt16LittleEndian(chunk(wav, "fmt "u8).AsSpan(14));
        if (bits != 16 && bits != 24) throw new Exception("Unsupported test PCM depth: " + bits);
        int width = bits / 8;
        bool floating = (flags & BassFlags.Float) != 0;
        int decodedWidth = floating ? 4 : 2;
        if (decoded.Length != pcm.Length / width * decodedWidth) return false;
        for (int i = 0, j = 0; i < pcm.Length; i += width, j += decodedWidth)
        {
            int sample = width == 2 ? BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan(i))
                : (pcm[i] | pcm[i + 1] << 8 | pcm[i + 2] << 16) << 8 >> 8;
            double expected = sample / Math.Pow(2, bits - 1);
            double actual = floating ? BitConverter.ToSingle(decoded, j)
                : BinaryPrimitives.ReadInt16LittleEndian(decoded.AsSpan(j)) / 32768.0;
            double tolerance = floating ? 1.0 / 8388608 : 1.0 / 32768;
            if (!double.IsFinite(actual) || Math.Abs(actual - expected) > tolerance) return false;
        }
        return true;
    }

    private static void check(bool condition, string message)
    {
        if (!condition) throw new Exception(message + "; BASS=" + Bass.LastError);
        Console.WriteLine("PASS v63 " + message);
    }

    public static void Run()
    {
        check(Bass.Init(0), "BASS initialises without an output device");
        try
        {
            using var resources = new ShredRuleset().CreateResourceStore();
            foreach (var file in Revision45Checks.Files)
            {
                byte[] wav = resources.Get("Samples/Gameplay/" + file.name + ".wav");
                check(Convert.ToHexString(SHA256.HashData(wav)).Equals(file.hash, StringComparison.OrdinalIgnoreCase),
                    file.name + " bundled WAV exactly matches the replacement attachment");
                // Same sample loading flags as osu-framework's SampleBassFactory.
                int sample = Bass.SampleLoad(wav, 0, wav.Length, 2, BassFlags.SampleOverrideLongestPlaying);
                check(sample != 0, file.name + " loads using framework flags");
                try
                {
                    var info = Bass.SampleGetInfo(sample);
                    check(info.Frequency == 44100 && info.Channels == 2 && info.OriginalResolution == 16,
                        file.name + " preserves original sample rate, stereo channels and source depth");
                    byte[] decoded = new byte[info.Length];
                    check(Bass.SampleGetData(sample, decoded) && MatchesDecoded(wav, decoded, info.Flags),
                        file.name + " BASS decode preserves waveform within output quantisation");
                    // Stream sample channels are the path used by lazer, including on Windows.
                    var streams = new List<int>();
                    try
                    {
                        for (int i = 0; i < 12; i++)
                        {
                            int channel = Bass.SampleGetChannel(sample, BassFlags.SampleChannelStream | BassFlags.Decode);
                            check(channel != 0, file.name + " stream channel " + i);
                            streams.Add(channel);
                        }
                        foreach (int channel in streams)
                            check(Bass.ChannelGetData(channel, decoded, decoded.Length) == decoded.Length && MatchesDecoded(wav, decoded, info.Flags),
                                file.name + " complete independent stream retains waveform");
                    }
                    finally { foreach (int channel in streams) Bass.StreamFree(channel); }
                }
                finally { Bass.SampleFree(sample); }
            }
        }
        finally { Bass.Free(); }
    }
}
