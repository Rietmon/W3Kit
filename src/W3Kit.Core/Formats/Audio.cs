using System.Buffers.Binary;

namespace W3Kit.Formats;

/// <summary>What the 1.27b game can play: WAV PCM and MP3. We compute the duration ourselves: cinematics rely on it.</summary>
public sealed record Audio(string Kind, int Ms, int Channels, int Rate, string? Problem)
{
    public static Audio Read(byte[] d)
    {
        if (d.Length > 44 && d.AsSpan(0, 4).SequenceEqual("RIFF"u8) && d.AsSpan(8, 4).SequenceEqual("WAVE"u8)) return Wav(d);
        if (d.Length > 4 && d.AsSpan(0, 4).SequenceEqual("fLaC"u8)) throw new InvalidDataException("FLAC does not play in the 1.27b game, use WAV or MP3");
        if (d.Length > 4 && d.AsSpan(0, 4).SequenceEqual("OggS"u8)) throw new InvalidDataException("OGG does not play in the 1.27b game, use WAV or MP3");
        return Mp3(d) ?? throw new InvalidDataException("this is neither WAV nor MP3");
    }
    static Audio Wav(byte[] d)
    {
        int I(int p) => BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p)); int S(int p) => BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p)); int format = 0, ch = 0, rate = 0, bytes = 0, bits = 0;
        for (long p = 12; p + 8 <= d.Length;)
        {
            int n = I((int)p + 4); if (n < 0) break;
            if (d.AsSpan((int)p, 4).SequenceEqual("fmt "u8) && p + 24 <= d.Length) { int q = (int)p + 8; format = S(q); ch = S(q + 2); rate = I(q + 4); bytes = I(q + 8); bits = S(q + 14); }
            if (d.AsSpan((int)p, 4).SequenceEqual("data"u8))
            {
                if (bytes <= 0) break; long len = Math.Min(n, d.Length - p - 8);
                var bad = format == 1 && (bits is 8 or 16) ? null : $"WAV {(format == 1 ? bits + " bit" : "of format " + format)}: the game reliably plays 16 bit PCM";
                return new("wav", (int)(len * 1000 / bytes), ch, rate, bad ?? (ch > 2 ? $"channels {ch}, 1 are allowed, or 2" : null));
            }
            p += 8 + (long)n + (n & 1);
        }
        throw new InvalidDataException("WAV is damaged: no header or data");
    }
    static readonly int[] V1 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320], V2 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
    static Audio? Mp3(byte[] d)
    {
        int p = 0; if (d.Length > 10 && d.AsSpan(0, 3).SequenceEqual("ID3"u8)) p = 10 + ((d[6] & 127) << 21 | (d[7] & 127) << 14 | (d[8] & 127) << 7 | d[9] & 127);
        double ms = 0; int frames = 0, ch = 0, rate = 0, skipped = 0;
        while (p + 4 <= d.Length)
        {
            int ver = d[p + 1] >> 3 & 3, layer = d[p + 1] >> 1 & 3, br = d[p + 2] >> 4, sr = d[p + 2] >> 2 & 3;
            if (d[p] != 0xFF || (d[p + 1] & 0xE0) != 0xE0 || ver == 1 || layer != 1 || br is 0 or 15 || sr == 3) { if (frames == 0 && ++skipped > 65536) return null; p++; continue; }
            int hz = new[] { 44100, 48000, 32000 }[sr] >> (ver == 3 ? 0 : ver == 2 ? 1 : 2), len = (ver == 3 ? 144 : 72) * (ver == 3 ? V1 : V2)[br] * 1000 / hz + (d[p + 2] >> 1 & 1);
            ms += (ver == 3 ? 1152000.0 : 576000.0) / hz; frames++; rate = hz; ch = d[p + 3] >> 6 == 3 ? 1 : 2; p += len;
        }
        return frames < 2 ? null : new("mp3", (int)ms, ch, rate, null);
    }
}
