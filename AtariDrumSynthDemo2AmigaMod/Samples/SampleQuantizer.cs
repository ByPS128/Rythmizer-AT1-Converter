namespace AtariDrumSynthDemo2AmigaMod.Samples;

/// <summary>
///     Převod vzorků na 8 bitů se znaménkem pro MOD. Všechny vzorky dostanou společné měřítko, aby zůstal zachovaný
///     poměr hlasitostí nástrojů (v MODu pak všechny hrají na hlasitost 64).
/// </summary>
internal static class SampleQuantizer
{
    /// <summary>Společné měřítko: největší kladná hodnota → 127, nejmenší záporná nejvýš → −128.</summary>
    public static double CommonScale(IEnumerable<double[]> samples)
    {
        double maxPositive = 0, maxNegative = 0;
        foreach (var sample in samples)
        {
            foreach (var value in sample)
            {
                maxPositive = Math.Max(maxPositive, value);
                maxNegative = Math.Max(maxNegative, -value);
            }
        }

        if (maxPositive <= 0 && maxNegative <= 0)
        {
            throw new InvalidDataException("Všechny vzorky jsou tiché, nelze určit měřítko.");
        }

        var positiveScale = maxPositive > 0 ? 127.0 / maxPositive : double.MaxValue;
        var negativeScale = maxNegative > 0 ? 128.0 / maxNegative : double.MaxValue;
        return Math.Min(positiveScale, negativeScale);
    }

    /// <summary>
    ///     Zaokrouhlí na sbyte. Výsledek začíná dvěma nulami (ProTracker u vzorku bez smyčky po dohrání dál opakuje
    ///     první slovo, takže musí být tiché) a má sudou délku (délka v MODu je ve slovech).
    /// </summary>
    public static sbyte[] ToSigned8(IReadOnlyList<double> sample, double scale)
    {
        var length = sample.Count + 2;
        if (length % 2 != 0)
        {
            length++;
        }

        var data = new sbyte[length];
        for (var i = 0; i < sample.Count; i++)
        {
            data[i + 2] = (sbyte) Math.Clamp(Math.Round(sample[i] * scale), sbyte.MinValue, sbyte.MaxValue);
        }

        return data;
    }
}
