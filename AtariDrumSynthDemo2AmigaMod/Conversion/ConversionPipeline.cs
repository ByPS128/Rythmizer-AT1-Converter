using System.Globalization;
using AtariDrumSynthDemo2AmigaMod.Audio;
using AtariDrumSynthDemo2AmigaMod.Mod;
using AtariDrumSynthDemo2AmigaMod.Output;
using AtariDrumSynthDemo2AmigaMod.Samples;
using AtariDrumSynthDemo2AmigaMod.Timeline;
using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Conversion;

/// <summary>
///     Celý převod: video → kroky a značky → zvuk (mřížka kroků, údery, klasifikace) → vzorky → MOD.
///     Podrobnosti a naměřené hodnoty jsou v docs/plans/mod-export.md.
/// </summary>
internal static class ConversionPipeline
{
    public const int AudioSampleRate = 44100;
    public const string ModFileName = "rythmizer-demo.mod";
    public const string TimelineFileName = "timeline.csv";
    public const string ModTitle = "Rythmizer demo";

    public static int Run(ConversionOptions options, TextWriter log)
    {
        var culture = CultureInfo.InvariantCulture;
        Directory.CreateDirectory(options.OutputDirectory);
        var period = ProTracker.PeriodOf(options.Note);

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
        var alpha = HighPassFilter.Alpha(tau, AudioSampleRate);
        log.WriteLine(string.Create(culture, $"    {audio.DurationSeconds:F2} s zvuku, horní propust záznamu τ = {tau * 1000:F1} ms (z {tauMeasurements} úseků ticha)"));
        var videoStepZero = timeline.FirstStepFrame / video.FramesPerSecond;
        var onsets = OnsetDetector.FindCleanOnsets(envelope, AudioSampleRate, audio.ToIndex(Math.Max(0, videoStepZero - 0.5)));
        var grid = StepGridFitter.Fit(onsets.Select(index => index / (double) AudioSampleRate).ToList(), videoPeriod, videoStepZero, timeline.Steps.Count);
        log.WriteLine(string.Create(culture,
            $"    krok {grid.PeriodSeconds * 1000:F4} ms (z {grid.FittedOnsets} začátků zvuku, odchylka σ {grid.ResidualStdMilliseconds:F2} ms, max {grid.ResidualMaxMilliseconds:F2} ms), obraz předbíhá zvuk o {grid.VideoLeadMilliseconds:F1} ms"));

        log.WriteLine("4/6 Určuji nástroj v každém kroku ...");
        var analyzer = new HitAnalyzer(audio, envelope, grid.PeriodSeconds);
        var decision = StepDecider.Decide(timeline, grid, analyzer);
        ReportDecisions(decision, log);

        log.WriteLine($"5/6 Vybírám a vyřezávám vzorky (nota {options.Note}, perioda {period}) ...");
        var extracted = SampleExtractor.Extract(audio, decision.Steps, alpha);
        var targetRate = ProTracker.SampleRateForPeriod(period);
        var resampled = extracted.Select(sample => KaiserResampler.Resample(sample.Data, sample.SampleRate, targetRate)).ToList();
        var scale = SampleQuantizer.CommonScale(resampled);
        var modSamples = new List<ModSample>();
        var samplesDirectory = Path.Combine(options.OutputDirectory, "samples");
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
        var (speed, bpm, rowSeconds) = ProTracker.ChooseTempo(grid.PeriodSeconds);
        var sampleIndex = extracted.Select((sample, index) => (sample.Instrument, index)).ToDictionary(item => item.Instrument, item => item.index);
        var stepInstruments = decision.Steps.Select(step => step.Instrument is { } instrument ? (int?) sampleIndex[instrument] : null).ToList();
        var monoPath = WriteModule(new SongDescription(ModTitle, modSamples, stepInstruments, period, speed, bpm), options.OutputDirectory, ModFileName);
        var pans = StereoPlanner.Plan(decision.Steps.Select(step => step.Instrument).ToList());
        var stereoPath = WriteModule(
            new SongDescription(ModTitle, modSamples, stepInstruments, period, speed, bpm, pans.Select(pan => pan?.Position ?? 0).ToList()),
            options.OutputDirectory,
            StereoModFileName);

        TimelineCsv.Write(Path.Combine(options.OutputDirectory, TimelineFileName), decision.Steps, AudioSampleRate);
        var drift = (rowSeconds - grid.PeriodSeconds) * (decision.Steps.Count - 1) * 1000;
        log.WriteLine(string.Create(culture,
            $"    rychlost {speed}, BPM {bpm}: řádek {rowSeconds * 1000:F3} ms ({(rowSeconds / grid.PeriodSeconds - 1) * 100:+0.000;-0.000} %, za celou píseň {drift:+0.0;-0.0} ms)"));
        log.WriteLine($"    mono (každý úder uprostřed) → {monoPath}");
        log.WriteLine($"    stereo → {stereoPath}");
        ReportStereo(pans, log);
        return 0;
    }

    public const string StereoModFileName = "rythmizer-demo-stereo.mod";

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

        // Každá salva začíná na jedné krajní poloze a končí na druhé.
        var salvos = played.Count(pan => pan.Role == PanRole.Salvo && Math.Abs(pan.Position) == 1) / 2;

        log.WriteLine($"    stereo: uprostřed (rytmus) {played.Count(pan => pan.Role == PanRole.Groove)} úderů, salvy s přejezdem {salvos} ({played.Count(pan => pan.Role == PanRole.Salvo)} úderů), " +
                      $"střídavě vlevo/vpravo {played.Count(pan => pan.Role == PanRole.Alternate)}, tomy na místě soupravy {played.Count(pan => pan.Role == PanRole.KitTom)}");
    }

    private static void ReportDecisions(DecisionResult decision, TextWriter log)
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
