namespace AtariDrumSynthDemo2AmigaMod.Audio;

/// <summary>Úder v jednom kroku: kde začíná a končí zvuk (indexy vzorků) a příznaky pro klasifikaci nástroje.</summary>
internal sealed record Hit(int Step, int OnsetIndex, int EndIndex, double[] Features)
{
    public int Length => EndIndex - OnsetIndex;
}

/// <summary>
///     Najde úder v kroku a spočítá jeho příznaky. Zvuky dema se nepřekrývají (každý je kratší než krok), takže úder
///     je zvuk mezi začátkem kroku a následujícím tichem.
/// </summary>
internal sealed class HitAnalyzer
{
    /// <summary>Ticho delší než 3 ms ukončuje zvuk.</summary>
    public const double EndSilenceSeconds = 0.003;

    /// <summary>Konec se hledá až 2,3 ms po začátku (krátké mezery mezi pulsy na začátku zvuku nejsou konec).</summary>
    public const double MinimumHitSeconds = 0.0023;

    private static readonly double[] BandEdgesHz = [0, 100, 200, 400, 800, 1600, 3200, 6400, 12800, 16000];
    private const int SpectrumLength = 8192;
    private const int EnvelopeBins = 21;
    private const double EnvelopeBinSeconds = 0.005;

    private readonly AudioSignal _signal;
    private readonly SignalEnvelope _envelope;
    private readonly double _windowSeconds;

    public HitAnalyzer(AudioSignal signal, SignalEnvelope envelope, double stepPeriodSeconds)
    {
        _signal = signal;
        _envelope = envelope;

        // Okno úderu končí 3,5 ms před dalším krokem, aby nezasáhlo do jeho zvuku.
        _windowSeconds = stepPeriodSeconds - 0.0035;
    }

    /// <summary>Úder v kroku se začátkem podle mřížky, nebo null, když je v kroku ticho.</summary>
    public Hit? Analyze(int step, double stepTimeSeconds)
    {
        var rate = _signal.SampleRate;
        var windowStart = _signal.ToIndex(stepTimeSeconds - 0.002);
        var windowEnd = windowStart + (int) (_windowSeconds * rate);
        if (windowStart < 1 || windowEnd >= _signal.Samples.Length)
        {
            return null;
        }

        var anySound = false;
        for (var i = windowStart; i < windowEnd && !anySound; i++)
        {
            anySound = !_envelope.Silent[i];
        }

        if (!anySound)
        {
            return null;
        }

        var onset = OnsetDetector.FindEdge(_envelope, _signal.ToIndex(stepTimeSeconds - 0.003), _signal.ToIndex(stepTimeSeconds + 0.010)) ?? windowStart + (int) (0.002 * rate);
        var end = FindEnd(onset, windowEnd);
        return new Hit(step, onset, end, ComputeFeatures(onset, end));
    }

    private int FindEnd(int onset, int limit)
    {
        var silenceRun = (int) Math.Round(EndSilenceSeconds * _signal.SampleRate);
        var run = 0;
        for (var i = onset + (int) Math.Round(MinimumHitSeconds * _signal.SampleRate); i < limit; i++)
        {
            run = _envelope.Silent[i] ? run + 1 : 0;
            if (run == silenceRun)
            {
                return i - silenceRun + 1;
            }
        }

        return limit;
    }

    /// <summary>
    ///     Příznaky: délka zvuku (3× kvůli váze), podíl energie v oktávových pásmech (log) a obálka aktivity
    ///     v 5ms oknech (3× kvůli váze). Spektrum se počítá z rozdílu vzorků (bez stejnosměrné složky a driftu horní
    ///     propusti) a sklon derivace se vrací dělením |2·sin(πf/fs)|².
    /// </summary>
    private double[] ComputeFeatures(int onset, int end)
    {
        var rate = _signal.SampleRate;
        var start = onset - (int) Math.Round(0.002 * rate);
        var length = Math.Min(end - start, SpectrumLength);
        var window = Fft.Hann(length);
        var segment = new double[length];
        for (var i = 0; i < length; i++)
        {
            segment[i] = _envelope.Difference[start + i] * window[i];
        }

        var power = Fft.PowerSpectrum(segment, SpectrumLength);
        var bands = new double[BandEdgesHz.Length - 1];
        for (var k = 0; k < power.Length; k++)
        {
            var frequency = k * (double) rate / SpectrumLength;
            var tilt = 2 * Math.Sin(Math.PI * Math.Max(frequency, 20) / rate);
            var compensated = power[k] / (tilt * tilt);
            for (var b = 0; b < bands.Length; b++)
            {
                if (frequency >= BandEdgesHz[b] && frequency < BandEdgesHz[b + 1])
                {
                    bands[b] += compensated;
                    break;
                }
            }
        }

        var total = bands.Sum() + 1e-30;
        var features = new List<double>();
        var durationMilliseconds = (end - start) * 1000.0 / rate;
        features.AddRange(Enumerable.Repeat(durationMilliseconds, 3));
        features.AddRange(bands.Select(b => Math.Log10(b / total + 1e-9)));

        var binLength = (int) (EnvelopeBinSeconds * rate);
        var envelope = new double[EnvelopeBins];
        for (var bin = 0; bin < EnvelopeBins; bin++)
        {
            double sum = 0;
            for (var i = 0; i < binLength; i++)
            {
                var index = start + bin * binLength + i;
                sum += index < _envelope.Activity.Length ? _envelope.Activity[index] : 0;
            }

            envelope[bin] = sum / binLength;
        }

        var peak = envelope.Max() + 1e-12;
        features.AddRange(envelope.Select(value => value / peak * 3));
        return features.ToArray();
    }
}
