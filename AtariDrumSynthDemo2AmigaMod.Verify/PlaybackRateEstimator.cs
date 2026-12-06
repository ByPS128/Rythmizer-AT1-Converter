namespace AtariDrumSynthDemo2AmigaMod.Verify;

/// <summary>
///     Změří, jakou rychlostí přehrávač hraje vzorky: úder v renderu se porovná se samotným vzorkem z MODu
///     převzorkovaným na různá časová měřítka; vyhraje měřítko s nejvyšší korelací. Měřítko 1 = přesně PAL Amiga
///     (perioda → PaulaClockPal / perioda), menší než 1 = přehrávač hraje vzorky pomaleji (nižší tón).
/// </summary>
internal static class PlaybackRateEstimator
{
    public const double MinimumScale = 0.97;
    public const double MaximumScale = 1.03;
    public const double ScaleStep = 0.0002;
    /// <summary>Posun kolem první hrany ve vzorcích renderu (hrana je určená na ±1 vzorek, přehrávače ji mírně rozmažou).</summary>
    private const int LagSearch = 3;

    /// <summary>Nejlepší měřítko pro jeden úder, nebo null, když je úder mimo render nebo korelace slabá.</summary>
    /// <param name="render">Render bez horní propusti (vzorky jsou unipolární, porovnává se přímo tvar).</param>
    /// <param name="onset">Index první hrany úderu v renderu.</param>
    /// <param name="sample">Data vzorku z MODu (8 bitů se znaménkem).</param>
    /// <param name="nominalRate">Frekvence vzorku při přehrání na PAL Amize.</param>
    /// <param name="renderRate">Vzorkovací frekvence renderu.</param>
    public static double? EstimateScale(IReadOnlyList<double> render, int onset, IReadOnlyList<sbyte> sample, double nominalRate, double renderRate)
    {
        // Začátek vzorku v renderu: první hrana vzorku převedená na vzorky renderu.
        var firstEdge = 0;
        while (firstEdge < sample.Count && sample[firstEdge] == 0)
        {
            firstEdge++;
        }

        if (firstEdge >= sample.Count)
        {
            return null;
        }

        var length = (int) ((sample.Count - firstEdge) * renderRate / nominalRate) - LagSearch - 2;
        var start = onset - (int) Math.Round(firstEdge * renderRate / nominalRate);
        if (length < 200 || start - LagSearch < 0 || start + length + LagSearch >= render.Count)
        {
            return null;
        }

        // Začátek je daný první hranou (nezávisí na měřítku), proto stačí malý posun kolem něj pro každé měřítko.
        // Hledat posun jen při měřítku 1 nejde: při 1% odchylce se tam zarovnání posune doprostřed vzorku.
        var bestScale = 1.0;
        var bestCorrelation = double.MinValue;
        for (var scale = MinimumScale; scale <= MaximumScale + 1e-12; scale += ScaleStep)
        {
            for (var lag = -LagSearch; lag <= LagSearch; lag++)
            {
                var correlation = Correlate(render, start + lag, length, sample, nominalRate * scale / renderRate);
                if (correlation > bestCorrelation)
                {
                    bestCorrelation = correlation;
                    bestScale = scale;
                }
            }
        }

        return bestCorrelation >= 0.8 ? bestScale : null;
    }

    /// <summary>Korelace renderu s vzorkem přehraným rychlostí <paramref name="step"/> vzorků vzorku na vzorek renderu.</summary>
    private static double Correlate(IReadOnlyList<double> render, int start, int length, IReadOnlyList<sbyte> sample, double step)
    {
        double sab = 0, saa = 0, sbb = 0, sa = 0, sb = 0;
        var n = 0;
        for (var i = 0; i < length; i++)
        {
            var position = i * step;
            var index = (int) position;
            if (index + 1 >= sample.Count)
            {
                break;
            }

            var fraction = position - index;
            var b = sample[index] + (sample[index + 1] - sample[index]) * fraction;
            var a = render[start + i];
            sab += a * b;
            saa += a * a;
            sbb += b * b;
            sa += a;
            sb += b;
            n++;
        }

        if (n < 2)
        {
            return double.MinValue;
        }

        var covariance = sab - sa * sb / n;
        var varianceA = saa - sa * sa / n;
        var varianceB = sbb - sb * sb / n;
        return varianceA > 0 && varianceB > 0 ? covariance / Math.Sqrt(varianceA * varianceB) : double.MinValue;
    }
}
