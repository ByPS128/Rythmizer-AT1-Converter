namespace AtariDrumSynthDemo2AmigaMod.Timeline;

/// <summary>Proložení přímky metodou nejmenších čtverců.</summary>
internal static class LinearFit
{
    public static (double Slope, double Intercept) Fit(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        if (x.Count != y.Count)
        {
            throw new ArgumentException("x a y musí mít stejný počet hodnot.");
        }

        if (x.Count < 2)
        {
            throw new ArgumentException("Na proložení přímky jsou potřeba aspoň dva body.");
        }

        var meanX = x.Average();
        var meanY = y.Average();
        double sxx = 0, sxy = 0;
        for (var i = 0; i < x.Count; i++)
        {
            sxx += (x[i] - meanX) * (x[i] - meanX);
            sxy += (x[i] - meanX) * (y[i] - meanY);
        }

        if (sxx == 0)
        {
            throw new ArgumentException("Všechna x jsou stejná, přímku nelze proložit.");
        }

        var slope = sxy / sxx;
        return (slope, meanY - slope * meanX);
    }
}
