namespace AtariDrumSynthDemo2AmigaMod.Audio;

/// <summary>Popis jednoho úderu pro porovnání dvou úderů: spektrum v třetinooktávách a obálka aktivity.</summary>
internal sealed record HitDescription(double[] BandLevelsDb, double[] Envelope);

/// <summary>
///     Metrika „zní stejně“: rozdíl spekter (efektivní hodnota rozdílu hladin ve třetinooktávách 60 Hz – 14 kHz, dB)
///     a korelace obálek (průměr |rozdílu| ve 2ms oknech). Šumové zvuky Atari se úder od úderu liší jemnou
///     strukturou, proto se neporovnává tvar vlny, ale to, co ucho slyší: barva (spektrum) a průběh (obálka).
///     Stejnou metriku používá výběr vzorku i ověření MODu.
/// </summary>
internal static class HitSimilarity
{
    public const double SegmentSeconds = 0.105;
    public const double PreRollSeconds = 0.001;
    public const double EnvelopeBinSeconds = 0.002;
    private const int SpectrumLength = 8192;
    private static readonly double[] BandCentersHz = BuildCenters();

    /// <summary>Váha korelace obálky v součtové vzdálenosti (10 × (1 − r) ~ jednotky dB).</summary>
    public const double EnvelopeWeight = 10;

    public static HitDescription Describe(IReadOnlyList<double> samples, int onsetIndex, int sampleRate)
    {
        var start = onsetIndex - (int) Math.Round(PreRollSeconds * sampleRate);
        var length = (int) (SegmentSeconds * sampleRate);
        if (start < 0 || start + length > samples.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(onsetIndex), "Úder je moc blízko okraje nahrávky.");
        }

        var segment = new double[length];
        for (var i = 0; i < length; i++)
        {
            segment[i] = samples[start + i];
        }

        // Odečtu přímku mezi krajními body: odstraní stejnosměrnou složku a pomalý drift horní propusti.
        var first = segment[0];
        var last = segment[^1];
        for (var i = 0; i < length; i++)
        {
            segment[i] -= first + (last - first) * i / (length - 1);
        }

        var window = Fft.Hann(length);
        var windowed = new double[length];
        for (var i = 0; i < length; i++)
        {
            windowed[i] = segment[i] * window[i];
        }

        var power = Fft.PowerSpectrum(windowed, SpectrumLength);
        var bands = new double[BandCentersHz.Length];
        var factor = Math.Pow(2, 1.0 / 6);
        for (var b = 0; b < bands.Length; b++)
        {
            var low = BandCentersHz[b] / factor;
            var high = BandCentersHz[b] * factor;
            double sum = 0;
            for (var k = 0; k < power.Length; k++)
            {
                var frequency = k * (double) sampleRate / SpectrumLength;
                if (frequency >= low && frequency < high)
                {
                    sum += power[k];
                }
            }

            bands[b] = 10 * Math.Log10(sum + 1e-12);
        }

        var binLength = (int) Math.Round(EnvelopeBinSeconds * sampleRate);
        var bins = length / binLength;
        var envelope = new double[bins];
        for (var bin = 0; bin < bins; bin++)
        {
            double sum = 0;
            for (var i = bin * binLength + 1; i < (bin + 1) * binLength; i++)
            {
                sum += Math.Abs(segment[i] - segment[i - 1]);
            }

            envelope[bin] = sum / (binLength - 1);
        }

        return new HitDescription(bands, envelope);
    }

    /// <summary>Efektivní hodnota rozdílu hladin pásem v dB.</summary>
    public static double SpectralDifferenceDb(HitDescription a, HitDescription b)
    {
        double sum = 0;
        for (var i = 0; i < a.BandLevelsDb.Length; i++)
        {
            var d = a.BandLevelsDb[i] - b.BandLevelsDb[i];
            sum += d * d;
        }

        return Math.Sqrt(sum / a.BandLevelsDb.Length);
    }

    public static double EnvelopeCorrelation(HitDescription a, HitDescription b) => Correlation(a.Envelope, b.Envelope);

    public static double Distance(HitDescription a, HitDescription b) =>
        SpectralDifferenceDb(a, b) + EnvelopeWeight * (1 - EnvelopeCorrelation(a, b));

    public static double Correlation(IReadOnlyList<double> a, IReadOnlyList<double> b)
    {
        var n = Math.Min(a.Count, b.Count);
        if (n < 2)
        {
            return 0;
        }

        double meanA = 0, meanB = 0;
        for (var i = 0; i < n; i++)
        {
            meanA += a[i];
            meanB += b[i];
        }

        meanA /= n;
        meanB /= n;
        double sab = 0, saa = 0, sbb = 0;
        for (var i = 0; i < n; i++)
        {
            sab += (a[i] - meanA) * (b[i] - meanB);
            saa += (a[i] - meanA) * (a[i] - meanA);
            sbb += (b[i] - meanB) * (b[i] - meanB);
        }

        return saa > 0 && sbb > 0 ? sab / Math.Sqrt(saa * sbb) : 0;
    }

    private static double[] BuildCenters()
    {
        var centers = new List<double>();
        for (var i = 0; ; i++)
        {
            var center = 60 * Math.Pow(2, i / 3.0);
            if (center >= 14000)
            {
                break;
            }

            centers.Add(center);
        }

        return centers.ToArray();
    }
}
