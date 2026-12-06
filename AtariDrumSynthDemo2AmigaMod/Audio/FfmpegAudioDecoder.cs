using System.Diagnostics;
using System.Globalization;

namespace AtariDrumSynthDemo2AmigaMod.Audio;

/// <summary>Dekóduje zvukovou stopu libovolného souboru přes ffmpeg na mono float.</summary>
internal static class FfmpegAudioDecoder
{
    /// <summary>
    ///     Vrátí mono signál jako průměr levého a pravého kanálu. Průměr počítám sám, protože převod ffmpeg -ac 1
    ///     kanály váhuje podle své matice a měnil by absolutní úroveň, na které stojí prahy detekce.
    /// </summary>
    public static AudioSignal DecodeMono(string mediaPath, int sampleRate, string ffmpegPath)
    {
        if (!File.Exists(mediaPath))
        {
            throw new FileNotFoundException("Soubor se zvukem neexistuje.", mediaPath);
        }

        var arguments = new[]
        {
            "-v", "error", "-i", mediaPath, "-vn", "-ac", "2", "-ar", sampleRate.ToString(CultureInfo.InvariantCulture),
            "-f", "f32le", "-acodec", "pcm_f32le", "-"
        };
        var raw = RunAndReadStdout(ffmpegPath, arguments);
        if (raw.Length % 8 != 0)
        {
            throw new InvalidDataException($"ffmpeg vrátil {raw.Length} bajtů, to není celý počet stereo vzorků float32.");
        }

        var frames = raw.Length / 8;
        var mono = new double[frames];
        for (var i = 0; i < frames; i++)
        {
            var left = BitConverter.ToSingle(raw, i * 8);
            var right = BitConverter.ToSingle(raw, i * 8 + 4);
            mono[i] = (left + right) / 2.0;
        }

        if (mono.Length == 0)
        {
            throw new InvalidDataException($"Soubor '{mediaPath}' nemá žádný zvuk.");
        }

        return new AudioSignal(mono, sampleRate);
    }

    /// <summary>Spustí ffmpeg a vrátí jeho standardní výstup; při chybě vyhodí výjimku s textem chyby ffmpeg.</summary>
    public static byte[] RunAndReadStdout(string ffmpegPath, IEnumerable<string> arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = ffmpegPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(startInfo) ?? throw new InvalidOperationException("Proces ffmpeg se nespustil.");
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new InvalidOperationException($"ffmpeg ('{ffmpegPath}') nejde spustit; je nainstalovaný a na PATH, případně zadej --ffmpeg <cesta>?", exception);
        }

        using (process)
        {
            var errorTask = process.StandardError.ReadToEndAsync();
            using var output = new MemoryStream();
            process.StandardOutput.BaseStream.CopyTo(output);
            process.WaitForExit();
            var errorText = errorTask.GetAwaiter().GetResult();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"ffmpeg skončil kódem {process.ExitCode}: {errorText.Trim()}");
            }

            return output.ToArray();
        }
    }
}
