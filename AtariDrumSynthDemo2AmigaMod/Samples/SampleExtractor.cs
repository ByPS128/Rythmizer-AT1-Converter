using AtariDrumSynthDemo2AmigaMod.Audio;
using AtariDrumSynthDemo2AmigaMod.Timeline;
using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Samples;

/// <summary>Vyříznutý zvuk jednoho nástroje (výstup POKEY, vzorkovací frekvence nahrávky).</summary>
/// <param name="SourceStep">Krok, ze kterého vzorek pochází.</param>
/// <param name="Candidates">Kolik úderů nástroje bylo k dispozici.</param>
/// <param name="CleanCandidates">Kolik z nich začínalo i končilo na nulové úrovni.</param>
internal sealed record ExtractedSample(
    int Instrument,
    string Name,
    int SourceStep,
    double[] Data,
    int SampleRate,
    double DurationMilliseconds,
    int Candidates,
    int CleanCandidates);

/// <summary>
///     Pro každý nástroj vybere nejtypičtější úder a vyřízne ho jako výstup POKEY:
///     <list type="number">
///         <item>Inverze horní propusti nahrávky dá unipolární pulsy se stejnosměrnou složkou, jak je vydává POKEY.</item>
///         <item>Nula vzorku = úroveň těsně před úderem (v tichu je výstup POKEY na nule).</item>
///         <item>„Čistý“ úder má stejnou úroveň před i po zvuku (nezůstal viset na nenulové úrovni).</item>
///         <item>Z čistých úderů vyhraje ten s nejmenší střední vzdáleností ke všem úderům nástroje (medoid).</item>
///     </list>
///     Průměrovat údery nejde: šumové zvuky mají v každém úderu jinou jemnou strukturu a průměr by je rozmazal.
/// </summary>
internal static class SampleExtractor
{
    /// <summary>Vzorek začíná 2 vzorky před první hranou zvuku.</summary>
    public const int PreRollSamples = 2;

    /// <summary>Po konci zvuku ještě 2 ms (doznění filtru nahrávky), lineárně stažené k nule.</summary>
    public const double TailSeconds = 0.002;

    /// <summary>Rozdíl úrovně před a po úderu do 10 % špičky je „čistý“ úder.</summary>
    public const double CleanLevelTolerance = 0.10;

    /// <summary>Medoid se počítá proti nejvýš tolika úderům (rovnoměrně vybraným), ať je výpočet krátký.</summary>
    public const int MaxComparedHits = 300;

    public static IReadOnlyList<ExtractedSample> Extract(AudioSignal signal, IReadOnlyList<StepDecision> decisions, double alpha)
    {
        var result = new List<ExtractedSample>();
        var groups = decisions
            .Where(decision => decision.Instrument is not null && decision.Hit is not null)
            .GroupBy(decision => decision.Instrument!.Value)
            .OrderBy(group => group.Key);
        foreach (var group in groups)
        {
            var candidates = group
                .Select(decision => Prepare(signal, decision.Hit!, alpha))
                .Where(candidate => candidate is not null)
                .Select(candidate => candidate!)
                .ToList();
            if (candidates.Count == 0)
            {
                continue;
            }

            var descriptions = candidates.Select(candidate => HitSimilarity.Describe(signal.Samples, candidate.Hit.OnsetIndex, signal.SampleRate)).ToList();
            var compared = EvenlySpaced(Enumerable.Range(0, candidates.Count).ToList(), MaxComparedHits);
            var pool = Enumerable.Range(0, candidates.Count).Where(i => candidates[i].IsClean).ToList();
            var cleanCount = pool.Count;
            if (pool.Count == 0)
            {
                pool = Enumerable.Range(0, candidates.Count).ToList();
            }

            var best = pool
                .Select(i => (Index: i, Score: Median(compared.Where(j => j != i).Select(j => HitSimilarity.Distance(descriptions[i], descriptions[j])).ToList())))
                .OrderBy(item => item.Score)
                .ThenBy(item => candidates[item.Index].Hit.Step)
                .First();
            var chosen = candidates[best.Index];
            result.Add(new ExtractedSample(
                group.Key,
                RythmizerScreen.RowNames[group.Key],
                chosen.Hit.Step,
                chosen.Data,
                signal.SampleRate,
                chosen.Hit.Length * 1000.0 / signal.SampleRate,
                candidates.Count,
                cleanCount));
        }

        return result;
    }

    internal sealed record Candidate(Hit Hit, double[] Data, bool IsClean);

    /// <summary>Vyřízne úder jako výstup POKEY; null, když je úder moc blízko okraje nahrávky.</summary>
    internal static Candidate? Prepare(AudioSignal signal, Hit hit, double alpha)
    {
        var rate = signal.SampleRate;
        var margin = (int) (0.010 * rate);
        var tail = (int) Math.Round(TailSeconds * rate);
        var from = hit.OnsetIndex - margin;
        var to = hit.EndIndex + margin;
        if (from < 0 || to > signal.Samples.Length)
        {
            return null;
        }

        var pokey = HighPassFilter.Invert(signal.Samples.AsSpan(from, to - from), alpha);
        var onset = hit.OnsetIndex - from;
        var end = hit.EndIndex - from;
        var zero = Mean(pokey, onset - (int) (0.0014 * rate), onset - 4);
        var after = Mean(pokey, end + (int) (0.0005 * rate), Math.Min(end + (int) (0.0034 * rate), pokey.Length));
        var body = pokey[onset..end].Select(value => value - zero).ToArray();
        var peak = SignalEnvelope.Percentile(body, 99.5);
        var isClean = peak > 0 && Math.Abs(after - zero) <= CleanLevelTolerance * peak;

        var start = onset - PreRollSamples;
        var stop = Math.Min(end + tail, pokey.Length);
        var data = new double[stop - start];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = pokey[start + i] - zero;
        }

        // Konec stáhnu lineárně k nule, ať vzorek nekončí skokem (cvaknutím), který v originále není.
        var fadeLength = Math.Min(tail, data.Length);
        for (var i = 0; i < fadeLength; i++)
        {
            var position = data.Length - fadeLength + i;
            data[position] *= 1.0 - (i + 1) / (double) fadeLength;
        }

        return new Candidate(hit, data, isClean);
    }

    private static double Mean(double[] values, int from, int to)
    {
        from = Math.Max(0, from);
        to = Math.Min(values.Length, to);
        if (to <= from)
        {
            return 0;
        }

        double sum = 0;
        for (var i = from; i < to; i++)
        {
            sum += values[i];
        }

        return sum / (to - from);
    }

    private static double Median(List<double> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        values.Sort();
        var middle = values.Count / 2;
        return values.Count % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
    }

    private static List<int> EvenlySpaced(List<int> items, int maximum)
    {
        if (items.Count <= maximum)
        {
            return items;
        }

        return Enumerable.Range(0, maximum).Select(i => items[(int) ((long) i * items.Count / maximum)]).ToList();
    }
}
