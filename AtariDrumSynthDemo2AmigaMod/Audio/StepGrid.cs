using AtariDrumSynthDemo2AmigaMod.Timeline;

namespace AtariDrumSynthDemo2AmigaMod.Audio;

/// <summary>Časy kroků ve zvuku: začátek kroku k = Offset + Period · k.</summary>
/// <param name="FittedOnsets">Počet začátků zvuků použitých v proložení.</param>
/// <param name="ResidualStdMilliseconds">Směrodatná odchylka začátků zvuků od mřížky.</param>
/// <param name="ResidualMaxMilliseconds">Největší odchylka začátku zvuku od mřížky.</param>
/// <param name="VideoLeadMilliseconds">O kolik obraz předbíhá zvuk (kladně = obraz dřív).</param>
internal sealed record StepGrid(
    double OffsetSeconds,
    double PeriodSeconds,
    int FittedOnsets,
    double ResidualStdMilliseconds,
    double ResidualMaxMilliseconds,
    double VideoLeadMilliseconds)
{
    public double StepTime(int step) => OffsetSeconds + PeriodSeconds * step;
}

/// <summary>
///     Zpřesní mřížku kroků podle zvuku. Video dává délku kroku s přesností na snímek (40 ms), zvuk na vzorek:
///     začátky zvuků po tichu se přiřadí ke krokům podle mřížky z videa a proloží se přímkou.
/// </summary>
internal static class StepGridFitter
{
    /// <summary>Začátek zvuku dál než 10 ms od mřížky se do druhého proložení nebere (jiný děj, ne úder).</summary>
    public const double OutlierSeconds = 0.010;

    public static StepGrid Fit(IReadOnlyList<double> onsetSeconds, double videoPeriodSeconds, double videoStepZeroSeconds, int stepCount)
    {
        if (onsetSeconds.Count < 2)
        {
            throw new InvalidDataException("Ve zvuku je méně než dva začátky úderů po tichu, mřížku kroků nelze určit.");
        }

        // Zpoždění zvuku za obrazem jako kruhový průměr fáze začátků vůči mřížce z videa.
        double sumSin = 0, sumCos = 0;
        foreach (var onset in onsetSeconds)
        {
            var phase = 2 * Math.PI * (onset - videoStepZeroSeconds) / videoPeriodSeconds;
            sumSin += Math.Sin(phase);
            sumCos += Math.Cos(phase);
        }

        var latency = Math.Atan2(sumSin, sumCos) / (2 * Math.PI) * videoPeriodSeconds;
        var points = new List<(double Step, double Time)>();
        foreach (var onset in onsetSeconds)
        {
            var step = Math.Round((onset - videoStepZeroSeconds - latency) / videoPeriodSeconds);
            if (step >= 0 && step < stepCount)
            {
                points.Add((step, onset));
            }
        }

        if (points.Count < 2)
        {
            throw new InvalidDataException("Začátky zvuků neleží v krocích z videa, mřížku kroků nelze určit.");
        }

        var (period, offset) = LinearFit.Fit(points.Select(p => p.Step).ToList(), points.Select(p => p.Time).ToList());

        // Druhé kolo bez odlehlých bodů.
        var kept = points.Where(p => Math.Abs(p.Time - (offset + period * p.Step)) <= OutlierSeconds).ToList();
        if (kept.Count >= 2)
        {
            (period, offset) = LinearFit.Fit(kept.Select(p => p.Step).ToList(), kept.Select(p => p.Time).ToList());
        }

        var residuals = kept.Select(p => p.Time - (offset + period * p.Step)).ToArray();
        var mean = residuals.Average();
        var std = Math.Sqrt(residuals.Select(r => (r - mean) * (r - mean)).Average());
        var lead = (offset - videoStepZeroSeconds) * 1000;
        return new StepGrid(offset, period, kept.Count, std * 1000, residuals.Max(Math.Abs) * 1000, lead);
    }
}
