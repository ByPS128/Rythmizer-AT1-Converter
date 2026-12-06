namespace AtariDrumSynthDemo2AmigaMod.Audio;

/// <summary>
///     Horní propust 1. řádu, kterou prošel zvuk Atari při záznamu (střídavá vazba výstupu). V nahrávce dema má
///     časovou konstantu asi 158 ms (mezní kmitočet 1 Hz). Pro vzorky ji vracím zpět (inverze), aby vzorek byl
///     přímo výstup POKEY: unipolární pulsy od nuly. Při ověření ji naopak přidávám k renderu MODu.
/// </summary>
internal static class HighPassFilter
{
    /// <summary>Časová konstanta změřená v nahrávce dema; použije se, když ji z nahrávky nejde odhadnout.</summary>
    public const double DefaultTimeConstantSeconds = 0.1579;

    public static double Alpha(double timeConstantSeconds, int sampleRate) => Math.Exp(-1.0 / (sampleRate * timeConstantSeconds));

    /// <summary>y[n] = α · (y[n-1] + x[n] − x[n-1]).</summary>
    public static double[] Apply(IReadOnlyList<double> x, double alpha)
    {
        var y = new double[x.Count];
        for (var n = 1; n < x.Count; n++)
        {
            y[n] = alpha * (y[n - 1] + x[n] - x[n - 1]);
        }

        return y;
    }

    /// <summary>
    ///     Obrácená propust: x[n] = x[n-1] + y[n]/α − y[n-1]. Vstup musí být absolutní signál (skutečná nula nahrávky),
    ///     ne s odečtenou základní úrovní, jinak se do výsledku přičte drift. Výsledek je určený až na konstantu
    ///     (x[0] = 0).
    /// </summary>
    public static double[] Invert(ReadOnlySpan<double> y, double alpha)
    {
        var x = new double[y.Length];
        for (var n = 1; n < y.Length; n++)
        {
            x[n] = x[n - 1] + y[n] / alpha - y[n - 1];
        }

        return x;
    }

    /// <summary>
    ///     Odhadne časovou konstantu z dlouhých úseků ticha, ve kterých signál po zvuku exponenciálně klesá k nule.
    ///     Vrací medián odhadů a jejich počet; bez vhodného úseku vrací výchozí hodnotu a počet 0.
    /// </summary>
    public static (double TimeConstantSeconds, int Measurements) EstimateTimeConstant(AudioSignal signal, SignalEnvelope envelope)
    {
        var minimumRun = (int) (0.045 * signal.SampleRate);
        var skip = (int) (0.003 * signal.SampleRate);
        var minimumMagnitude = envelope.Level * 0.02;
        var estimates = new List<double>();
        var samples = signal.Samples;
        var index = 0;
        while (index < samples.Length)
        {
            if (!envelope.Silent[index])
            {
                index++;
                continue;
            }

            var runStart = index;
            while (index < samples.Length && envelope.Silent[index])
            {
                index++;
            }

            var start = runStart + skip;
            var end = index - skip;
            if (end - start < minimumRun)
            {
                continue;
            }

            var estimate = FitDecay(samples, start, end, minimumMagnitude, signal.SampleRate);
            if (estimate is { } tau)
            {
                estimates.Add(tau);
            }
        }

        if (estimates.Count == 0)
        {
            return (DefaultTimeConstantSeconds, 0);
        }

        estimates.Sort();
        return (estimates[estimates.Count / 2], estimates.Count);
    }

    private static double? FitDecay(double[] samples, int start, int end, double minimumMagnitude, int sampleRate)
    {
        var sign = Math.Sign(samples[start]);
        if (sign == 0)
        {
            return null;
        }

        var times = new List<double>();
        var logs = new List<double>();
        for (var i = start; i < end; i++)
        {
            if (Math.Sign(samples[i]) != sign || Math.Abs(samples[i]) < minimumMagnitude)
            {
                return null;
            }

            times.Add((i - start) / (double) sampleRate);
            logs.Add(Math.Log(Math.Abs(samples[i])));
        }

        var (slope, _) = Timeline.LinearFit.Fit(times, logs);
        if (slope >= 0)
        {
            return null;
        }

        var tau = -1.0 / slope;

        // Rozumný rozsah střídavé vazby audio výstupu; mimo něj jde o jiný děj (doznívání, šum).
        return tau is > 0.02 and < 2.0 ? tau : null;
    }
}
