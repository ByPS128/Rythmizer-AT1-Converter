namespace AtariDrumSynthDemo2AmigaMod.Classification;

/// <summary>Výsledek klasifikace: nástroj a poměr vzdálenosti k nejbližší a druhé nejbližší třídě (menší = jistější).</summary>
internal sealed record AudioClassification(int Instrument, double Margin);

/// <summary>
///     Klasifikátor nejbližšího středu: příznaky se standardizují (průměr a směrodatná odchylka trénovací sady),
///     střed třídy je medián po složkách (odolný vůči chybně označeným krokům), rozhoduje eukleidovská vzdálenost.
/// </summary>
internal sealed class InstrumentClassifier
{
    private readonly double[] _mean;
    private readonly double[] _scale;
    private readonly Dictionary<int, double[]> _centroids;

    private InstrumentClassifier(double[] mean, double[] scale, Dictionary<int, double[]> centroids)
    {
        _mean = mean;
        _scale = scale;
        _centroids = centroids;
    }

    public IReadOnlyCollection<int> Classes => _centroids.Keys;

    public static InstrumentClassifier Train(IReadOnlyList<(double[] Features, int Instrument)> samples)
    {
        if (samples.Count == 0)
        {
            throw new ArgumentException("Klasifikátor nemá žádná trénovací data.", nameof(samples));
        }

        var dimension = samples[0].Features.Length;
        if (samples.Any(sample => sample.Features.Length != dimension))
        {
            throw new ArgumentException("Všechny vektory příznaků musí mít stejnou délku.", nameof(samples));
        }

        var mean = new double[dimension];
        var scale = new double[dimension];
        for (var d = 0; d < dimension; d++)
        {
            mean[d] = samples.Average(sample => sample.Features[d]);
            var variance = samples.Average(sample => (sample.Features[d] - mean[d]) * (sample.Features[d] - mean[d]));
            scale[d] = Math.Sqrt(variance) + 1e-9;
        }

        var centroids = new Dictionary<int, double[]>();
        foreach (var group in samples.GroupBy(sample => sample.Instrument))
        {
            var standardized = group.Select(sample => Standardize(sample.Features, mean, scale)).ToList();
            var centroid = new double[dimension];
            for (var d = 0; d < dimension; d++)
            {
                centroid[d] = Median(standardized.Select(vector => vector[d]).ToArray());
            }

            centroids[group.Key] = centroid;
        }

        return new InstrumentClassifier(mean, scale, centroids);
    }

    public AudioClassification Classify(double[] features)
    {
        if (features.Length != _mean.Length)
        {
            throw new ArgumentException($"Čekám {_mean.Length} příznaků, přišlo {features.Length}.", nameof(features));
        }

        var z = Standardize(features, _mean, _scale);
        var distances = _centroids
            .Select(pair => (Instrument: pair.Key, Distance: Distance(z, pair.Value)))
            .OrderBy(item => item.Distance)
            .ToList();
        var margin = distances.Count > 1 ? distances[0].Distance / (distances[1].Distance + 1e-12) : 0;
        return new AudioClassification(distances[0].Instrument, margin);
    }

    private static double[] Standardize(double[] features, double[] mean, double[] scale)
    {
        var z = new double[features.Length];
        for (var d = 0; d < features.Length; d++)
        {
            z[d] = (features[d] - mean[d]) / scale[d];
        }

        return z;
    }

    private static double Distance(double[] a, double[] b)
    {
        double sum = 0;
        for (var d = 0; d < a.Length; d++)
        {
            sum += (a[d] - b[d]) * (a[d] - b[d]);
        }

        return Math.Sqrt(sum);
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        var middle = values.Length / 2;
        return values.Length % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
    }
}
