namespace AtariDrumSynthDemo2AmigaMod.Audio;

/// <summary>Mono zvuk se vzorkovací frekvencí.</summary>
internal sealed record AudioSignal(double[] Samples, int SampleRate)
{
    public double DurationSeconds => Samples.Length / (double) SampleRate;

    public int ToIndex(double seconds) => (int) Math.Round(seconds * SampleRate);
}

/// <summary>
///     Odvozené průběhy, na kterých stojí detekce úderů. Prahy jsou poměrné k úrovni nahrávky (99,9. percentil
///     absolutní hodnoty), takže nezávisí na hlasitosti záznamu.
/// </summary>
internal sealed class SignalEnvelope
{
    /// <summary>Okno klouzavého průměru aktivity (1 ms při 44,1 kHz).</summary>
    public const int ActivityWindow = 44;

    /// <summary>Aktivita pod tímto podílem úrovně je ticho (v nahrávce: 0,002 při úrovni 0,5).</summary>
    public const double SilenceFraction = 0.004;

    /// <summary>Skok mezi sousedními vzorky nad tímto podílem úrovně je hrana zvuku (0,02 při úrovni 0,5).</summary>
    public const double EdgeFraction = 0.04;

    private SignalEnvelope(double[] difference, double[] activity, bool[] silent, double level)
    {
        Difference = difference;
        Activity = activity;
        Silent = silent;
        Level = level;
    }

    /// <summary>Rozdíl sousedních vzorků (odstraní stejnosměrnou složku a pomalý pokles po horní propusti).</summary>
    public double[] Difference { get; }

    /// <summary>Klouzavý průměr |rozdílu| přes 1 ms: kolik se signál hýbe.</summary>
    public double[] Activity { get; }

    public bool[] Silent { get; }

    public double Level { get; }

    public double SilenceThreshold => Level * SilenceFraction;

    public double EdgeThreshold => Level * EdgeFraction;

    public static SignalEnvelope Create(IReadOnlyList<double> samples)
    {
        var count = samples.Count;
        var difference = new double[count];
        for (var i = 1; i < count; i++)
        {
            difference[i] = samples[i] - samples[i - 1];
        }

        var activity = new double[count];
        var half = ActivityWindow / 2;
        double sum = 0;

        // Centrovaný klouzavý průměr |rozdílu| (stejně jako numpy.convolve(..., mode="same") v prototypu).
        for (var i = 0; i < count + half; i++)
        {
            if (i < count)
            {
                sum += Math.Abs(difference[i]);
            }

            var drop = i - ActivityWindow;
            if (drop >= 0)
            {
                sum -= Math.Abs(difference[drop]);
            }

            var center = i - half;
            if (center >= 0 && center < count)
            {
                activity[center] = sum / ActivityWindow;
            }
        }

        var level = Percentile(samples.Select(Math.Abs).ToArray(), 99.9);
        if (level <= 0)
        {
            throw new InvalidDataException("Nahrávka je úplně tichá.");
        }

        var silent = new bool[count];
        var threshold = level * SilenceFraction;
        for (var i = 0; i < count; i++)
        {
            silent[i] = activity[i] < threshold;
        }

        return new SignalEnvelope(difference, activity, silent, level);
    }

    public static double Percentile(double[] values, double percent)
    {
        if (values.Length == 0)
        {
            throw new ArgumentException("Prázdná řada nemá percentil.", nameof(values));
        }

        var sorted = (double[]) values.Clone();
        Array.Sort(sorted);
        var position = (sorted.Length - 1) * percent / 100.0;
        var lower = (int) Math.Floor(position);
        var upper = Math.Min(lower + 1, sorted.Length - 1);
        return sorted[lower] + (sorted[upper] - sorted[lower]) * (position - lower);
    }
}
