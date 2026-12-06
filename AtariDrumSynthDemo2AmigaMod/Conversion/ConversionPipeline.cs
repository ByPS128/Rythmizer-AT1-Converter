using System.Diagnostics;
using System.Globalization;
using AtariDrumSynthDemo2AmigaMod.Atari;
using AtariDrumSynthDemo2AmigaMod.Audio;
using AtariDrumSynthDemo2AmigaMod.Mod;
using AtariDrumSynthDemo2AmigaMod.Output;
using AtariDrumSynthDemo2AmigaMod.Samples;
using AtariDrumSynthDemo2AmigaMod.Timeline;
using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Conversion;

/// <summary>
///     Převod na MOD ze dvou vstupů. Oba dodají kroky s nástrojem a úderem ve zvuku, zvuk a délku kroku; vzorky,
///     MOD mono a stereo a osu kroků pak vyrobí společné <see cref="Finish" />.
///     <list type="bullet">
///         <item>Video: kroky a značky z obrazu, mřížka a údery ze zvuku (docs/plans/mod-export.md).</item>
///         <item>XEX: data dema z kódu programu, zvuk a začátky kroků z emulátoru 6502 + POKEY (docs/plans/xex-input.md).</item>
///     </list>
/// </summary>
internal static class ConversionPipeline
{
    public const int AudioSampleRate = 44100;
    public const string ModTitle = "Rythmizer demo";

    /// <summary>Rozmazání hrany zvuku dolní propustí POKEY (půl délky filtru 0,73 ms) s rezervou.</summary>
    private const double RestCheckMarginSeconds = 0.001;

    private const double SilenceTolerance = 1e-4;

    public static string ModFileName(InputKind input) => $"rythmizer-demo-{ConversionOptions.Suffix(input)}.mod";

    public static string StereoModFileName(InputKind input) => $"rythmizer-demo-{ConversionOptions.Suffix(input)}-stereo.mod";

    public static string TimelineFileName(InputKind input) => $"timeline-{ConversionOptions.Suffix(input)}.csv";

    public static string SamplesDirectoryName(InputKind input) => $"samples-{ConversionOptions.Suffix(input)}";

    /// <summary>Co dodá vstup: kroky, zvuk, inverze horní propusti pro vzorky (1 = žádná) a průměrná délka kroku.</summary>
    private sealed record InputResult(IReadOnlyList<StepDecision> Steps, AudioSignal Audio, double Alpha, double StepSeconds);

    /// <param name="stereo">Pravidla stereo verze (definice v Program.cs).</param>
    public static int Run(ConversionOptions options, StereoRules stereo, TextWriter log)
    {
        var input = options.Input ?? throw new ArgumentException("Není zadaný vstup (--input video|xex).");
        stereo.Validate();
        Directory.CreateDirectory(options.OutputDirectory);
        var result = input switch
        {
            InputKind.Video => FromVideo(options, log),
            InputKind.Xex => FromXex(options, log),
            _ => throw new ArgumentOutOfRangeException(nameof(options))
        };
        Finish(result, input, options, stereo, log);
        return 0;
    }

    private static InputResult FromVideo(ConversionOptions options, TextWriter log)
    {
        var culture = CultureInfo.InvariantCulture;
        log.WriteLine($"1/6 Čtu snímky videa {options.VideoPath} ...");
        var video = VideoAnalyzer.Analyze(options.VideoPath);
        log.WriteLine(string.Create(culture, $"    {video.Frames.Count} snímků, {video.FramesPerSecond:F4} fps"));

        log.WriteLine("2/6 Skládám kroky sekvenceru z počítadla STEP NUMBER a značek ...");
        var timeline = VideoStepTimeline.Build(video.Frames);
        var videoPeriod = timeline.FramesPerStep / video.FramesPerSecond;
        log.WriteLine(string.Create(culture,
            $"    kroky {timeline.Steps[0].Number}–{timeline.Steps[^1].Number}, krok {timeline.FramesPerStep:F4} snímku = {videoPeriod * 1000:F3} ms, odchylka začátků do {timeline.MaxFitResidualFrames:F2} snímku"));
        log.WriteLine($"    kroky se spolehlivou značkou: {timeline.Steps.Count(step => step.MarkerRow is not null)}");

        log.WriteLine("3/6 Dekóduji zvuk a měřím mřížku kroků ...");
        var audio = FfmpegAudioDecoder.DecodeMono(options.VideoPath, AudioSampleRate, options.FfmpegPath);
        var envelope = SignalEnvelope.Create(audio.Samples);
        var (tau, tauMeasurements) = HighPassFilter.EstimateTimeConstant(audio, envelope);
        log.WriteLine(string.Create(culture, $"    {audio.DurationSeconds:F2} s zvuku, horní propust záznamu τ = {tau * 1000:F1} ms (z {tauMeasurements} úseků ticha)"));
        var videoStepZero = timeline.FirstStepFrame / video.FramesPerSecond;
        var onsets = OnsetDetector.FindCleanOnsets(envelope, AudioSampleRate, audio.ToIndex(Math.Max(0, videoStepZero - 0.5)));
        var grid = StepGridFitter.Fit(onsets.Select(index => index / (double) AudioSampleRate).ToList(), videoPeriod, videoStepZero, timeline.Steps.Count);
        log.WriteLine(string.Create(culture,
            $"    krok {grid.PeriodSeconds * 1000:F4} ms (z {grid.FittedOnsets} začátků zvuku, odchylka σ {grid.ResidualStdMilliseconds:F2} ms, max {grid.ResidualMaxMilliseconds:F2} ms), obraz předbíhá zvuk o {grid.VideoLeadMilliseconds:F1} ms"));

        log.WriteLine("4/6 Určuji nástroj v každém kroku ...");
        var analyzer = new HitAnalyzer(audio, envelope, grid.PeriodSeconds);
        var decision = StepDecider.Decide(timeline, grid, analyzer);
        ReportVideoDecisions(decision, log);
        return new InputResult(decision.Steps, audio, HighPassFilter.Alpha(tau, AudioSampleRate), grid.PeriodSeconds);
    }

    private static InputResult FromXex(ConversionOptions options, TextWriter log)
    {
        var culture = CultureInfo.InvariantCulture;
        log.WriteLine($"1/6 Čtu program {options.XexPath} ...");
        if (!File.Exists(options.XexPath))
        {
            throw new FileNotFoundException("Program Rythmizer (XEX) neexistuje.", options.XexPath);
        }

        var image = RythmizerUnpacker.Unpack(XexFile.Parse(File.ReadAllBytes(options.XexPath)));
        log.WriteLine($"    bootovací obraz na ${image.BootLoadAddress:X4}, {image.Records.Count} záznamů zavaděče, start programu ${image.EntryAddress:X4}");

        log.WriteLine("2/6 Hledám v kódu demo a nástroje ...");
        var program = RythmizerAnalyzer.Analyze(image);
        var rests = program.DemoSteps.Count(step => step is null);
        log.WriteLine(string.Create(culture,
            $"    demo na ${program.DemoAddress:X4}: {program.DemoSteps.Count} kroků (pauz {rests}), tempo {program.DemoTempo}, výška snare {program.DemoSnarePitch}, tón snare ${program.DemoSnareTone:X2}"));
        log.WriteLine("    " + string.Join(", ", program.InstrumentByKey.OrderBy(pair => pair.Value ?? 99)
            .Select(pair => $"${pair.Key:X2}={(pair.Value is { } row ? RythmizerScreen.RowNames[row] : RythmizerScreen.RowNames[RythmizerScreen.SkipRow])}")));

        log.WriteLine("3/6 Přehrávám demo v emulátoru 6502 + POKEY ...");
        var watch = Stopwatch.StartNew();
        var render = RythmizerDemoRenderer.Render(image, program, AudioSampleRate);
        var starts = render.StepStartSeconds;
        var steps = Enumerable.Range(0, starts.Length).Select(k => (double) k).ToList();
        var (period, _) = LinearFit.Fit(steps, starts.ToList());
        var durations = starts.Zip(starts.Skip(1).Append(render.EndSeconds), (a, b) => b - a).ToArray();
        log.WriteLine(string.Create(culture,
            $"    {render.EndSeconds - starts[0]:F2} s dema za {watch.Elapsed.TotalSeconds:F1} s, krok {period * 1000:F4} ms (jednotlivé kroky {durations.Min() * 1000:F2}–{durations.Max() * 1000:F2} ms podle nástroje)"));
        if (render.UsedUnsupportedPokeyFeature)
        {
            log.WriteLine("    POZOR: program zapnul spojení kanálů nebo horní propust POKEY, které emulace neumí.");
        }

        log.WriteLine("4/6 Hledám údery ve zvuku emulace ...");
        var audio = new AudioSignal(render.Audio.Select(value => (double) value).ToArray(), AudioSampleRate);
        var envelope = SignalEnvelope.Create(audio.Samples);
        var analyzer = new HitAnalyzer(audio, envelope, durations.Min());
        var decisions = new List<StepDecision>();
        var warnings = new List<string>();
        for (var k = 0; k < starts.Length; k++)
        {
            // Začátky kroků jsou přesné, takže pauza se ověří přímo: od 1 ms po začátku do 1 ms před dalším krokem
            // musí být ticho (dolní propust POKEY rozmaže hranu zvuku o 0,73 ms na obě strany). Rozbor úderu (okno od
            // 2 ms před začátkem kvůli nepřesné mřížce videa) se pouští jen na kroky s nástrojem.
            var instrument = program.DemoSteps[k];
            Hit? hit = null;
            if (instrument is null)
            {
                if (!IsSilent(audio, starts[k] + RestCheckMarginSeconds, durations[k] - 2 * RestCheckMarginSeconds))
                {
                    warnings.Add($"Krok {k}: pauza, ale zvuk hraje.");
                }
            }
            else if ((hit = analyzer.Analyze(k, starts[k])) is null)
            {
                warnings.Add($"Krok {k}: {RythmizerScreen.RowNames[instrument.Value]}, ale ve zvuku ticho.");
            }

            decisions.Add(new StepDecision(k, starts[k], instrument, DecisionSource.Program, null, null, hit));
        }

        log.WriteLine($"    {decisions.Count(step => step.Hit is not null)} úderů, pauz {decisions.Count(step => step.Hit is null)}");
        foreach (var warning in warnings.Take(10))
        {
            log.WriteLine($"    POZOR: {warning}");
        }

        // Výstup POKEY v emulaci nemá horní propust, vzorky se proto neinvertují (α = 1).
        return new InputResult(decisions, audio, 1.0, period);
    }

    /// <summary>Výstup POKEY v tichu je přesně 0 (všechny hlasitosti 0); povolený je jen šum zaokrouhlení filtru.</summary>
    internal static bool IsSilent(AudioSignal audio, double fromSeconds, double lengthSeconds)
    {
        var from = Math.Max(0, audio.ToIndex(fromSeconds));
        var to = Math.Min(audio.Samples.Length, audio.ToIndex(fromSeconds + lengthSeconds));
        for (var i = from; i < to; i++)
        {
            if (Math.Abs(audio.Samples[i]) > SilenceTolerance)
            {
                return false;
            }
        }

        return true;
    }

    private static void Finish(InputResult result, InputKind input, ConversionOptions options, StereoRules stereo, TextWriter log)
    {
        var culture = CultureInfo.InvariantCulture;
        var period = ProTracker.PeriodOf(options.Note);
        log.WriteLine($"5/6 Vybírám a vyřezávám vzorky (nota {options.Note}, perioda {period}) ...");
        var extracted = SampleExtractor.Extract(result.Audio, result.Steps, result.Alpha);
        var targetRate = ProTracker.SampleRateForPeriod(period);
        var resampled = extracted.Select(sample => KaiserResampler.Resample(sample.Data, sample.SampleRate, targetRate)).ToList();
        var scale = SampleQuantizer.CommonScale(resampled);
        var modSamples = new List<ModSample>();
        var samplesDirectory = Path.Combine(options.OutputDirectory, SamplesDirectoryName(input));
        Directory.CreateDirectory(samplesDirectory);
        for (var i = 0; i < extracted.Count; i++)
        {
            var data = SampleQuantizer.ToSigned8(resampled[i], scale);
            modSamples.Add(new ModSample(extracted[i].Name, data));
            var wavPath = Path.Combine(samplesDirectory, $"{i + 1:D2}-{extracted[i].Name.Replace(' ', '-')}.wav");
            WavWriter.WriteSigned8(wavPath, data, (int) Math.Round(targetRate));
            log.WriteLine(string.Create(culture,
                $"    {i + 1,2} {extracted[i].Name,-10} z kroku {extracted[i].SourceStep,4}, {extracted[i].DurationMilliseconds,5:F1} ms, {data.Length,5} B, čistých úderů {extracted[i].CleanCandidates}/{extracted[i].Candidates}"));
        }

        log.WriteLine("6/6 Sestavuji MOD ...");
        var (speed, bpm, rowSeconds) = ProTracker.ChooseTempo(result.StepSeconds);
        var sampleIndex = extracted.Select((sample, index) => (sample.Instrument, index)).ToDictionary(item => item.Instrument, item => item.index);
        var stepInstruments = result.Steps.Select(step => step.Instrument is { } instrument ? (int?) sampleIndex[instrument] : null).ToList();
        var monoPath = WriteModule(new SongDescription(ModTitle, modSamples, stepInstruments, period, speed, bpm), options.OutputDirectory, ModFileName(input));
        var pans = StereoPlanner.Plan(result.Steps.Select(step => step.Instrument).ToList(), stereo);
        var stereoPath = WriteModule(
            new SongDescription(ModTitle, modSamples, stepInstruments, period, speed, bpm, pans.Select(pan => pan?.Position ?? 0).ToList()),
            options.OutputDirectory,
            StereoModFileName(input));

        TimelineCsv.Write(Path.Combine(options.OutputDirectory, TimelineFileName(input)), result.Steps, AudioSampleRate);
        var drift = (rowSeconds - result.StepSeconds) * (result.Steps.Count - 1) * 1000;
        log.WriteLine(string.Create(culture,
            $"    rychlost {speed}, BPM {bpm}: řádek {rowSeconds * 1000:F3} ms ({(rowSeconds / result.StepSeconds - 1) * 100:+0.000;-0.000} %, za celou píseň {drift:+0.0;-0.0} ms)"));
        log.WriteLine($"    mono (každý úder uprostřed) → {monoPath}");
        log.WriteLine($"    stereo → {stereoPath}");
        ReportStereo(pans, log);
    }

    private static string WriteModule(SongDescription song, string directory, string fileName)
    {
        var module = ModBuilder.Build(song);
        var path = Path.Combine(directory, fileName);
        using var stream = File.Create(path);
        ModWriter.Write(module, stream);
        return path;
    }

    private static void ReportStereo(IReadOnlyList<StepPan?> pans, TextWriter log)
    {
        var played = pans.Where(pan => pan is not null).Select(pan => pan!.Value).ToList();

        // Salva bubnů je souvislá řada kroků s rolí Salvo (pauza nebo jiný nástroj ji ukončí).
        var salvos = Enumerable.Range(0, pans.Count).Count(i => pans[i]?.Role == PanRole.Salvo && (i == 0 || pans[i - 1]?.Role != PanRole.Salvo));
        log.WriteLine($"    stereo: uprostřed {played.Count(pan => pan.Role == PanRole.Groove)} úderů, salvy bubnů střídavě vlevo/vpravo {salvos} ({played.Count(pan => pan.Role == PanRole.Salvo)} úderů)");
    }

    private static void ReportVideoDecisions(DecisionResult decision, TextWriter log)
    {
        var steps = decision.Steps;
        log.WriteLine($"    podle značky {steps.Count(s => s.Source == DecisionSource.Marker)}, podle zvuku {steps.Count(s => s.Source == DecisionSource.Audio)}, ticho {steps.Count(s => s.Source == DecisionSource.Silence)}");
        var counts = steps.Where(s => s.Instrument is not null).GroupBy(s => s.Instrument!.Value).OrderBy(g => g.Key)
            .Select(g => $"{RythmizerScreen.RowNames[g.Key]} {g.Count()}");
        log.WriteLine($"    {string.Join(", ", counts)}");
        var disagreements = steps.Where(s => s.Source == DecisionSource.Marker && s.Instrument is not null && s.AudioClass is { } audio && audio.Instrument != s.Instrument).ToList();
        if (disagreements.Count > 0)
        {
            var worstMargin = disagreements.Min(s => s.AudioClass!.Margin);
            log.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"    značka a zvuk se liší v {disagreements.Count} krocích (rozhoduje značka; jistota zvuku tam je nízká, poměr vzdáleností ≥ {worstMargin:F2})"));
        }

        var audioSteps = steps.Where(s => s.Source == DecisionSource.Audio).ToList();
        if (audioSteps.Count > 0)
        {
            log.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"    kroky podle zvuku: nejméně jistý poměr vzdáleností {audioSteps.Max(s => s.AudioClass!.Margin):F2} (1 = nerozhodnuto)"));
        }

        foreach (var warning in decision.Warnings)
        {
            log.WriteLine($"    POZOR: {warning}");
        }
    }
}
