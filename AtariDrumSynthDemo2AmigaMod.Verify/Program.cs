using System.Globalization;
using System.Text;
using AtariDrumSynthDemo2AmigaMod.Audio;
using AtariDrumSynthDemo2AmigaMod.Conversion;
using AtariDrumSynthDemo2AmigaMod.Output;

namespace AtariDrumSynthDemo2AmigaMod.Verify;

/// <summary>
///     Ověří, že MOD zní jako Atari demo: přehraje ho přes libopenmpt (reference) a Petrův ModPlayer a každý úder
///     porovná s originálem (spektrum, obálka, časování, rychlost přehrávání vzorků, u sterea i polohu úderů).
///     Pro poslech zapíše WAV: ab-*.wav vlevo originál, vpravo MOD; stereo-*.wav samotný stereo render.
/// </summary>
internal static class Program
{
    private const string Usage =
        """
        Ověření MODu proti originálnímu zvuku dema.

        Použití: AtariDrumSynthDemo2AmigaMod.Verify [--video <cesta>] [--mod <cesta>]... [--timeline <cesta>] [--out <složka>] [--ffmpeg <cesta>]

          --video     záznam dema (výchozí Resources/demo-song.mp4 vedle programu)
          --mod       MOD k ověření, lze zadat víckrát (výchozí ./output/rythmizer-demo.mod a ./output/rythmizer-demo-stereo.mod)
          --timeline  osa kroků z převodu (výchozí ./output/timeline.csv)
          --out       složka pro WAV k poslechu (výchozí ./output/verify)
          --ffmpeg    cesta k ffmpeg s libopenmpt (výchozí ffmpeg z PATH)
        """;

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            var video = Path.Combine(AppContext.BaseDirectory, "Resources", "demo-song.mp4");
            var mods = new List<string>();
            var timelinePath = Path.Combine("output", ConversionPipeline.TimelineFileName);
            var outputDirectory = Path.Combine("output", "verify");
            var ffmpeg = "ffmpeg";
            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--help" or "-h" or "/?":
                        Console.WriteLine(Usage);
                        return 0;
                    case "--video" when i + 1 < args.Length:
                        video = args[++i];
                        break;
                    case "--mod" when i + 1 < args.Length:
                        mods.Add(args[++i]);
                        break;
                    case "--timeline" when i + 1 < args.Length:
                        timelinePath = args[++i];
                        break;
                    case "--out" when i + 1 < args.Length:
                        outputDirectory = args[++i];
                        break;
                    case "--ffmpeg" when i + 1 < args.Length:
                        ffmpeg = args[++i];
                        break;
                    default:
                        throw new ArgumentException($"Neznámý nebo neúplný parametr '{args[i]}'.");
                }
            }

            if (mods.Count == 0)
            {
                mods.Add(Path.Combine("output", ConversionPipeline.ModFileName));
                mods.Add(Path.Combine("output", ConversionPipeline.StereoModFileName));
            }

            return Run(video, mods, timelinePath, outputDirectory, ffmpeg);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or InvalidOperationException or InvalidDataException)
        {
            Console.Error.WriteLine($"Chyba: {exception.Message}");
            return 1;
        }
    }

    private static int Run(string video, IReadOnlyList<string> mods, string timelinePath, string outputDirectory, string ffmpeg)
    {
        foreach (var mod in mods)
        {
            if (!File.Exists(mod))
            {
                throw new FileNotFoundException("MOD k ověření neexistuje; nejdřív spusť převod.", mod);
            }
        }

        var timeline = TimelineCsv.Read(timelinePath);
        Console.WriteLine($"Originál: {video}");
        var original = FfmpegAudioDecoder.DecodeMono(video, ConversionPipeline.AudioSampleRate, ffmpeg);
        var envelope = SignalEnvelope.Create(original.Samples);
        var (tau, _) = HighPassFilter.EstimateTimeConstant(original, envelope);
        var alpha = HighPassFilter.Alpha(tau, ConversionPipeline.AudioSampleRate);
        var originalStep = (timeline[^1].TimeSeconds - timeline[0].TimeSeconds) / (timeline[^1].Step - timeline[0].Step);
        var nominalRow = Mod.ProTracker.ChooseTempo(originalStep).RowSeconds;
        var seconds = (timeline.Count + 8) * nominalRow * 1.05;
        Directory.CreateDirectory(outputDirectory);

        var allOk = true;
        foreach (var mod in mods)
        {
            var modSamples = ModSamples.Load(mod);
            var modName = Path.GetFileNameWithoutExtension(mod);
            foreach (var renderer in new IModRenderer[] { new OpenMptRenderer(ffmpeg), new ModPlayerRenderer() })
            {
                Console.WriteLine();
                Console.WriteLine($"=== {Path.GetFileName(mod)} × {renderer.Name} ===");
                var render = renderer.Render(mod, seconds);
                var report = RenderComparer.Compare(renderer.Name, original, timeline, render, alpha, nominalRow, modSamples);
                var ok = Print(report);
                allOk &= ok;
                WriteListeningFiles(outputDirectory, modName, report, render, original, timeline);
            }
        }

        Console.WriteLine();
        Console.WriteLine(allOk
            ? "VÝSLEDEK: MOD zní jako originál (údery v mezích proměnlivosti originálu, nic nechybí ani nepřebývá, stereo sedí)."
            : "VÝSLEDEK: některá kontrola neprošla, viz výpis výše.");
        Console.WriteLine($"Poslech: {Path.GetFullPath(outputDirectory)} (ab-*.wav: vlevo originál, vpravo MOD; stereo-*.wav: render stereo verze)");
        return allOk ? 0 : 2;
    }

    /// <summary>Vypíše výsledek a vrátí, jestli prošel. U libopenmpt (reference) se hlídá i tempo a výška tónu.</summary>
    private static bool Print(ComparisonReport report)
    {
        var culture = CultureInfo.InvariantCulture;
        var isReference = report.Renderer == "libopenmpt";
        Console.WriteLine(string.Create(culture,
            $"Řádek {report.RowSeconds * 1000:F3} ms proti kroku originálu {report.OriginalStepSeconds * 1000:F3} ms: tempo {report.TempoDeviationPercent:+0.000;-0.000} %, za celou píseň {report.DriftOverSongMilliseconds:+0;-0} ms"));
        Console.WriteLine(string.Create(culture,
            $"Údery: shoda {report.MatchedHits}, chybí {report.MissingHits}, navíc {report.ExtraHits}; rozptyl začátků σ {report.OnsetJitterStdMilliseconds:F2} ms (max {report.OnsetJitterMaxMilliseconds:F1} ms)"));
        Console.WriteLine(string.Create(culture,
            $"Rychlost přehrávání vzorků proti PAL Amize: vzorky trvají o {report.PlaybackRatePercent:+0.00;-0.00} % déle (kladně = pomaleji, nižší tón)"));
        var stereoOk = true;
        if (report.PannedHits > 0)
        {
            // ModPlayer v režimu Stereo dělí kanály jako Amiga (1+4 vlevo, 2+3 vpravo), tam musí poloha sedět přesně.
            // libopenmpt stereo ve výchozím nastavení zúží; kontroluje se, že polohy drží pořadí a poměr.
            stereoOk = isReference
                ? report.PanCorrelation >= 0.98
                : report.StereoWidth > 0.9 && report.PanMaxError < 0.1;
            Console.WriteLine(string.Create(culture,
                $"Stereo: {report.PannedHits} úderů mimo střed, šířka {report.StereoWidth * 100:F0} % (100 % = poloha přesně podle MODu), největší odchylka polohy {report.PanMaxError:F3}, korelace poloh {report.PanCorrelation:F4} {(stereoOk ? "" : "NE")}"));
        }
        else
        {
            Console.WriteLine(string.Create(culture, $"Stereo: všechny údery uprostřed (mono verze), největší odchylka od středu {report.PanMaxError:F3}"));
            stereoOk = report.PanMaxError < 0.1;
        }

        Console.WriteLine("Nástroj      úderů  spektrum dB (originál sám)  obálka r (originál sám)  OK");
        foreach (var item in report.Instruments)
        {
            Console.WriteLine(string.Create(culture,
                $"{item.Name,-12} {item.Hits,5}  {item.SpectralDb,6:F2} ({item.BaselineSpectralDb,5:F2})         {item.EnvelopeCorrelation,6:F3} ({item.BaselineEnvelopeCorrelation,5:F3})        {(item.SpectrumOk && item.EnvelopeOk ? "ano" : "NE")}"));
        }

        var referenceOk = !isReference ||
                          Math.Abs(report.TempoDeviationPercent) < 0.1 && Math.Abs(report.PlaybackRatePercent) < 0.5 && report.OnsetJitterStdMilliseconds < 5;
        return referenceOk && stereoOk && report.MissingHits == 0 && report.ExtraHits == 0 &&
               report.Instruments.All(item => item.SpectrumOk && item.EnvelopeOk);
    }

    /// <summary>
    ///     ab-*.wav: vlevo originál, vpravo MOD (součet kanálů, po horní propusti jako záznam, srovnaná hlasitost);
    ///     stereo-*.wav: render stereo verze tak, jak ho vydá přehrávač.
    /// </summary>
    private static void WriteListeningFiles(string directory, string modName, ComparisonReport report, StereoRender render, AudioSignal original, IReadOnlyList<TimelineRow> timeline)
    {
        var rate = original.SampleRate;
        var originalStart = Math.Max(0, (int) ((timeline[0].TimeSeconds - 0.5) * rate));
        var renderStart = Math.Max(0, (int) ((report.RenderOffsetSeconds - 0.5) * rate));
        var length = Math.Min(original.Samples.Length - originalStart, report.RenderHighPassed.Length - renderStart);
        var ab = new double[length * 2];
        for (var i = 0; i < length; i++)
        {
            ab[2 * i] = original.Samples[originalStart + i];
            ab[2 * i + 1] = report.RenderHighPassed[renderStart + i];
        }

        var name = report.Renderer.ToLowerInvariant();
        WavWriter.WriteFloat16(Path.Combine(directory, $"ab-{modName}-{name}.wav"), Normalize(ab), rate, channels: 2);
        if (report.PannedHits > 0)
        {
            var stereo = new double[render.Left.Length * 2];
            for (var i = 0; i < render.Left.Length; i++)
            {
                stereo[2 * i] = render.Left[i];
                stereo[2 * i + 1] = render.Right[i];
            }

            WavWriter.WriteFloat16(Path.Combine(directory, $"stereo-{modName}-{name}.wav"), Normalize(stereo), rate, channels: 2);
        }
    }

    private static double[] Normalize(double[] samples)
    {
        var peak = Math.Max(1e-9, samples.Max(Math.Abs));
        return samples.Select(value => value * 0.9 / peak).ToArray();
    }
}
