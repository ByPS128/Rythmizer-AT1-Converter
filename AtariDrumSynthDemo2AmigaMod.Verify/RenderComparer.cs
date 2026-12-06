using AtariDrumSynthDemo2AmigaMod.Audio;
using AtariDrumSynthDemo2AmigaMod.Output;
using AtariDrumSynthDemo2AmigaMod.Timeline;
using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Verify;

/// <summary>Porovnání úderů jednoho nástroje: render proti originálu a pro srovnání dva různé údery originálu.</summary>
/// <param name="SpectralDb">Medián rozdílu spekter render × originál (dB).</param>
/// <param name="BaselineSpectralDb">Medián rozdílu spekter dvou různých úderů originálu (dB): tak moc se liší originál sám.</param>
internal sealed record InstrumentComparison(
    string Name,
    int Hits,
    double SpectralDb,
    double BaselineSpectralDb,
    double EnvelopeCorrelation,
    double BaselineEnvelopeCorrelation)
{
    /// <summary>Spektrum je v pořádku, když se od originálu neliší o víc než 1,5 dB nad jeho vlastní proměnlivost.</summary>
    public bool SpectrumOk => SpectralDb <= BaselineSpectralDb + 1.5;

    /// <summary>Obálka je v pořádku, když koreluje nejvýš o 0,08 hůř než dva údery originálu mezi sebou.</summary>
    public bool EnvelopeOk => EnvelopeCorrelation >= BaselineEnvelopeCorrelation - 0.08;
}

/// <param name="RowSeconds">Skutečná délka řádku v renderu (proložení začátků zvuků).</param>
/// <param name="OnsetJitterStdMilliseconds">Rozptyl začátků úderů vůči vlastní mřížce: render proti originálu.</param>
/// <param name="PlaybackRatePercent">
///     O kolik déle trvají vzorky v renderu proti PAL Amize (kladně = pomalejší přehrání vzorku = nižší tón).
/// </param>
/// <param name="PannedHits">Údery, které mají podle MODu znít mimo střed (poloha dál než 0,1 od středu).</param>
/// <param name="StereoWidth">Naměřená poloha / poloha podle MODu (1 = přehrávač drží stereo přesně, 0 = mono).</param>
/// <param name="PanMaxError">Největší rozdíl naměřené polohy úderu a polohy podle MODu (stupnice −1 … +1).</param>
/// <param name="PanCorrelation">
///     Korelace naměřených poloh s polohami podle MODu: drží přehrávač pořadí a poměr poloh, i když stereo zúží
///     (libopenmpt kanály Amigy ve výchozím nastavení nerozhazuje naplno).
/// </param>
internal sealed record ComparisonReport(
    string Renderer,
    double RowSeconds,
    double OriginalStepSeconds,
    double TempoDeviationPercent,
    double DriftOverSongMilliseconds,
    double OnsetJitterStdMilliseconds,
    double OnsetJitterMaxMilliseconds,
    double PlaybackRatePercent,
    int MatchedHits,
    int MissingHits,
    int ExtraHits,
    IReadOnlyList<InstrumentComparison> Instruments,
    double RenderOffsetSeconds,
    double Gain,
    double[] RenderHighPassed,
    int PannedHits,
    double StereoWidth,
    double PanMaxError,
    double PanCorrelation);

/// <summary>
///     Porovná render MODu s originálním zvukem dema. Render se nejdřív prožene stejnou horní propustí jako záznam
///     Atari (vzorky jsou výstup POKEY před ní). Porovnává se po úderech, každý proti své mřížce, takže výsledek nezkreslí
///     přehrávač, který hraje v jiném tempu; odchylka tempa a rychlosti přehrávání vzorků se hlásí zvlášť.
///     Zvuk se porovnává na součtu kanálů se zachováním výkonu: oba kanály hrají týž vzorek se stejným znaménkem, takže
///     sign(L + R) · √(L² + R²) je úder v plné hlasitosti bez ohledu na polohu; poloha se měří zvlášť z energií L a R.
/// </summary>
internal static class RenderComparer
{
    private const int SampleRate = 44100;

    /// <summary>Ticho přidané před render (0,5 s); časy v renderu (RenderOffsetSeconds) jsou včetně něj.</summary>
    public const int LeadingSilenceSamples = SampleRate / 2;

    public static ComparisonReport Compare(
        string rendererName,
        AudioSignal original,
        IReadOnlyList<TimelineRow> timeline,
        StereoRender render,
        double alpha,
        double nominalRowSeconds,
        ModSamples modSamples)
    {
        var first = timeline[0];
        var last = timeline[^1];
        var originalStep = (last.TimeSeconds - first.TimeSeconds) / (last.Step - first.Step);

        // První nota zní hned od začátku renderu; bez ticha před ní by ji detektor začátků po tichu nenašel.
        var length = Math.Min(render.Left.Length, render.Right.Length);
        var padded = new double[LeadingSilenceSamples + length];
        var paddedLeft = new double[padded.Length];
        var paddedRight = new double[padded.Length];
        for (var i = 0; i < length; i++)
        {
            var l = render.Left[i];
            var r = render.Right[i];
            paddedLeft[LeadingSilenceSamples + i] = l;
            paddedRight[LeadingSilenceSamples + i] = r;
            padded[LeadingSilenceSamples + i] = Math.Sign(l + r) * Math.Sqrt(l * l + r * r);
        }

        var renderHp = HighPassFilter.Apply(padded, alpha);
        var renderEnvelope = SignalEnvelope.Create(renderHp);
        var onsets = OnsetDetector.FindCleanOnsets(renderEnvelope, SampleRate).Select(i => i / (double) SampleRate).ToList();
        var firstPlayedStep = timeline.First(row => row.Instrument is not null).Step;
        var (rowSeconds, renderOffset) = FitRenderGrid(onsets, nominalRowSeconds, timeline.Count, firstPlayedStep);

        var segment = (int) (HitSimilarity.SegmentSeconds * SampleRate) + 100;

        var pairs = new List<(TimelineRow Row, int OriginalOnset, int RenderOnset)>();
        var jitter = new List<double>();
        var rates = new List<double>();
        var ratesPerInstrument = new Dictionary<int, int>();
        var pans = new List<(double Expected, double Measured)>();
        var missing = 0;
        foreach (var row in timeline)
        {
            if (row.Instrument is null || row.OnsetSeconds is not { } originalOnsetSeconds)
            {
                continue;
            }

            var gridTime = renderOffset + rowSeconds * row.Step;
            var renderOnset = OnsetDetector.FindEdge(renderEnvelope, (int) ((gridTime - 0.003) * SampleRate), (int) ((gridTime + 0.010) * SampleRate));
            var originalOnset = (int) Math.Round(originalOnsetSeconds * SampleRate);
            if (renderOnset is not { } onset || onset + segment >= renderHp.Length || originalOnset + segment >= original.Samples.Length)
            {
                missing++;
                continue;
            }

            pairs.Add((row, originalOnset, onset));
            if (modSamples.StepVolumes.TryGetValue(row.Step, out var volumes))
            {
                double energyLeft = 0, energyRight = 0;
                for (var i = onset; i < onset + segment; i++)
                {
                    energyLeft += paddedLeft[i] * paddedLeft[i];
                    energyRight += paddedRight[i] * paddedRight[i];
                }

                pans.Add((ModSamples.Position(volumes.Left, volumes.Right), ModSamples.Position(Math.Sqrt(energyLeft), Math.Sqrt(energyRight))));
            }

            jitter.Add((onset / (double) SampleRate - gridTime - (originalOnsetSeconds - row.TimeSeconds)) * 1000);
            // Rychlost přehrávání vzorků: delší vzorky (≥ 60 ms) jsou citlivější, stačí 20 úderů na nástroj.
            var instrument = row.Instrument.Value;
            if (modSamples.ByInstrument.TryGetValue(instrument, out var sampleData) &&
                sampleData.Length / modSamples.NominalRate >= 0.060 &&
                ratesPerInstrument.GetValueOrDefault(instrument) < 20 &&
                PlaybackRateEstimator.EstimateScale(padded, onset, sampleData, modSamples.NominalRate, SampleRate) is { } scale)
            {
                rates.Add(scale);
                ratesPerInstrument[instrument] = ratesPerInstrument.GetValueOrDefault(instrument) + 1;
            }
        }

        if (pairs.Count == 0)
        {
            throw new InvalidDataException($"{rendererName}: v renderu jsem nenašel žádný úder z osy kroků.");
        }

        // Vyrovnání hlasitosti energií úderů (render je tišší nebo hlasitější podle přehrávače).
        double originalEnergy = 0, renderEnergy = 0;
        foreach (var (_, originalOnset, renderOnset) in pairs)
        {
            for (var i = 0; i < segment; i++)
            {
                originalEnergy += original.Samples[originalOnset + i] * original.Samples[originalOnset + i];
                renderEnergy += renderHp[renderOnset + i] * renderHp[renderOnset + i];
            }
        }

        var gain = Math.Sqrt(originalEnergy / renderEnergy);
        var scaled = renderHp.Select(value => value * gain).ToArray();

        var instruments = new List<InstrumentComparison>();
        var random = new Random(1);
        foreach (var group in pairs.GroupBy(pair => pair.Row.Instrument!.Value).OrderBy(g => g.Key))
        {
            var items = group.ToList();
            var spectral = new List<double>();
            var envelope = new List<double>();
            var baselineSpectral = new List<double>();
            var baselineEnvelope = new List<double>();
            foreach (var item in items)
            {
                var originalDescription = HitSimilarity.Describe(original.Samples, item.OriginalOnset, SampleRate);
                var renderDescription = HitSimilarity.Describe(scaled, item.RenderOnset, SampleRate);
                spectral.Add(HitSimilarity.SpectralDifferenceDb(originalDescription, renderDescription));
                envelope.Add(HitSimilarity.EnvelopeCorrelation(originalDescription, renderDescription));
                if (items.Count > 1)
                {
                    var other = items[random.Next(items.Count)];
                    if (other.Row.Step == item.Row.Step)
                    {
                        other = items[(items.IndexOf(item) + 1) % items.Count];
                    }

                    var otherDescription = HitSimilarity.Describe(original.Samples, other.OriginalOnset, SampleRate);
                    baselineSpectral.Add(HitSimilarity.SpectralDifferenceDb(originalDescription, otherDescription));
                    baselineEnvelope.Add(HitSimilarity.EnvelopeCorrelation(originalDescription, otherDescription));
                }
            }

            instruments.Add(new InstrumentComparison(
                RythmizerScreen.RowNames[group.Key],
                items.Count,
                Median(spectral),
                baselineSpectral.Count > 0 ? Median(baselineSpectral) : double.NaN,
                Median(envelope),
                baselineEnvelope.Count > 0 ? Median(baselineEnvelope) : double.NaN));
        }

        var extra = onsets.Count(time =>
        {
            var step = (int) Math.Round((time - renderOffset) / rowSeconds);
            return step >= 0 && step < timeline.Count && timeline[step].Instrument is null;
        });
        var jitterMean = jitter.Average();
        return new ComparisonReport(
            rendererName,
            rowSeconds,
            originalStep,
            (rowSeconds / originalStep - 1) * 100,
            (rowSeconds - originalStep) * (last.Step - first.Step) * 1000,
            Math.Sqrt(jitter.Select(j => (j - jitterMean) * (j - jitterMean)).Average()),
            jitter.Max(j => Math.Abs(j - jitterMean)),
            rates.Count > 0 ? (1 / Median(rates) - 1) * 100 : double.NaN,
            pairs.Count,
            missing,
            extra,
            instruments,
            renderOffset,
            gain,
            scaled,
            pans.Count(pan => Math.Abs(pan.Expected) > 0.1),
            StereoWidth(pans),
            pans.Count > 0 ? pans.Max(pan => Math.Abs(pan.Measured - pan.Expected)) : double.NaN,
            HitSimilarity.Correlation(pans.Select(pan => pan.Expected).ToList(), pans.Select(pan => pan.Measured).ToList()));
    }

    /// <summary>
    ///     Mřížka řádků renderu. Přehrávač může hrát o procenta jiným tempem (ModPlayer před opravou v PR 1 o 1,27 %), takže za stovky
    ///     kroků by přiřazení k řádkům ujelo; proložení se proto rozšiřuje postupně (16, 32, 64 … kroků).
    /// </summary>
    internal static (double RowSeconds, double OffsetSeconds) FitRenderGrid(IReadOnlyList<double> onsets, double nominalRowSeconds, int stepCount, int firstPlayedStep)
    {
        if (onsets.Count < 2)
        {
            throw new InvalidDataException("Render nemá dost začátků zvuků na určení tempa.");
        }

        var period = nominalRowSeconds;

        // První začátek zvuku v renderu patří prvnímu kroku, ve kterém hraje nástroj.
        var offset = onsets[0] - period * firstPlayedStep;
        for (var window = 16; ; window *= 2)
        {
            var points = new List<(double Step, double Time)>();
            foreach (var time in onsets)
            {
                var step = Math.Round((time - offset) / period);
                if (step < 0 || step >= Math.Min(window, stepCount))
                {
                    continue;
                }

                if (Math.Abs(time - (offset + period * step)) < 0.3 * period)
                {
                    points.Add((step, time));
                }
            }

            if (points.Count >= 2)
            {
                (period, offset) = LinearFit.Fit(points.Select(p => p.Step).ToList(), points.Select(p => p.Time).ToList());
            }

            if (window >= stepCount)
            {
                return (period, offset);
            }
        }
    }

    /// <summary>Sklon naměřené polohy proti poloze podle MODu u úderů mimo střed (přímka přes počátek).</summary>
    private static double StereoWidth(List<(double Expected, double Measured)> pans)
    {
        var panned = pans.Where(pan => Math.Abs(pan.Expected) > 0.1).ToList();
        if (panned.Count == 0)
        {
            return double.NaN;
        }

        return panned.Sum(pan => pan.Expected * pan.Measured) / panned.Sum(pan => pan.Expected * pan.Expected);
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        var middle = values.Count / 2;
        return values.Count % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
    }
}
