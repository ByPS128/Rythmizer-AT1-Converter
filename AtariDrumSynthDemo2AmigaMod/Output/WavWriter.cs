using System.Text;

namespace AtariDrumSynthDemo2AmigaMod.Output;

/// <summary>Minimální zápis PCM WAV (mono 8 bitů pro vzorky MODu, 16 bitů pro delší zvuky).</summary>
internal static class WavWriter
{
    /// <summary>8bitový WAV je bez znaménka (128 = nula), proto se ke vzorku se znaménkem přičte 128.</summary>
    public static void WriteSigned8(string path, IReadOnlyList<sbyte> samples, int sampleRate)
    {
        var data = new byte[samples.Count];
        for (var i = 0; i < samples.Count; i++)
        {
            data[i] = (byte) (samples[i] + 128);
        }

        Write(path, data, sampleRate, channels: 1, bitsPerSample: 8);
    }

    /// <summary>Zapíše 16bitový WAV; hodnoty jsou v rozsahu −1 až 1 (mimo rozsah se ořežou).</summary>
    public static void WriteFloat16(string path, IReadOnlyList<double> samples, int sampleRate, int channels = 1)
    {
        var data = new byte[samples.Count * 2];
        for (var i = 0; i < samples.Count; i++)
        {
            var value = (short) Math.Clamp(Math.Round(samples[i] * 32767), short.MinValue, short.MaxValue);
            data[2 * i] = (byte) (value & 0xFF);
            data[2 * i + 1] = (byte) ((value >> 8) & 0xFF);
        }

        Write(path, data, sampleRate, channels, bitsPerSample: 16);
    }

    private static void Write(string path, byte[] data, int sampleRate, int channels, int bitsPerSample)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream, Encoding.ASCII);
        var blockAlign = channels * bitsPerSample / 8;
        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + data.Length);
        writer.Write("WAVE"u8.ToArray());
        writer.Write("fmt "u8.ToArray());
        writer.Write(16);
        writer.Write((short) 1);
        writer.Write((short) channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * blockAlign);
        writer.Write((short) blockAlign);
        writer.Write((short) bitsPerSample);
        writer.Write("data"u8.ToArray());
        writer.Write(data.Length);
        writer.Write(data);
    }
}
