using AtariDrumSynthDemo2AmigaMod.Audio;
using ModPlayer;
using ModPlayer.SongLoaders;

namespace AtariDrumSynthDemo2AmigaMod.Verify;

/// <summary>Render MODu: levý a pravý kanál, 44,1 kHz.</summary>
internal sealed record StereoRender(double[] Left, double[] Right);

/// <summary>Přehrávač MODu do pole vzorků.</summary>
internal interface IModRenderer
{
    string Name { get; }

    StereoRender Render(string modPath, double seconds);
}

/// <summary>
///     libopenmpt (knihovna OpenMPT) přes ffmpeg: přesná emulace ProTrackeru, slouží jako reference.
/// </summary>
internal sealed class OpenMptRenderer(string ffmpegPath) : IModRenderer
{
    public string Name => "libopenmpt";

    public StereoRender Render(string modPath, double seconds)
    {
        var raw = FfmpegAudioDecoder.RunAndReadStdout(ffmpegPath,
        [
            "-v", "error", "-f", "libopenmpt", "-sample_rate", "44100", "-i", modPath, "-ac", "2", "-f", "f32le", "-acodec", "pcm_f32le", "-"
        ]);
        var frames = Math.Min(raw.Length / 8, (int) (seconds * 44100));
        var left = new double[frames];
        var right = new double[frames];
        for (var i = 0; i < frames; i++)
        {
            left[i] = BitConverter.ToSingle(raw, 8 * i);
            right[i] = BitConverter.ToSingle(raw, 8 * i + 4);
        }

        return new StereoRender(left, right);
    }
}

/// <summary>
///     Petrův ModPlayer (C:\repo\github\ByPS\ModPlayer) jako knihovna: ModPlay.Read() plní buffer stejně, jako když
///     hraje přes NAudio. Read() při každém volání píše do konzole tečku, proto se konzole po dobu renderu odpojí.
///     Režim Stereo (kanály 1 a 4 vlevo, 2 a 3 vpravo jako Amiga); StereoPan s hodnotou pod 100 by kanály celé smíchal
///     do sebe (celočíselné dělení _stereoPanValue / 100 + 1 = 1) a stereo by zaniklo.
/// </summary>
internal sealed class ModPlayerRenderer : IModRenderer
{
    public string Name => "ModPlayer";

    public StereoRender Render(string modPath, double seconds)
    {
        var song = SongLoader.LoadFromFile(modPath);
        using var player = new ModPlay();
        player.PrepareToPlay(song, 44100, 16, ChannelsVariation.Stereo, 64);
        var total = (int) (seconds * 44100);
        var left = new double[total];
        var right = new double[total];
        var buffer = new byte[4410 * 4];
        var written = 0;
        var console = Console.Out;
        Console.SetOut(TextWriter.Null);
        try
        {
            while (written < total)
            {
                var bytes = player.Read(buffer, 0, buffer.Length);
                if (bytes <= 0)
                {
                    break;
                }

                for (var i = 0; i + 3 < bytes && written < total; i += 4)
                {
                    left[written] = BitConverter.ToInt16(buffer, i) / 32768.0;
                    right[written] = BitConverter.ToInt16(buffer, i + 2) / 32768.0;
                    written++;
                }
            }
        }
        finally
        {
            Console.SetOut(console);
        }

        return new StereoRender(left, right);
    }
}
