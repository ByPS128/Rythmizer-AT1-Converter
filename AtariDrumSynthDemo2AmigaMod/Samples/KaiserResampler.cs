namespace AtariDrumSynthDemo2AmigaMod.Samples;

/// <summary>
///     Převzorkování libovolným poměrem: okenní sinc s Kaiserovým oknem. Mezní kmitočet je 95 % Nyquistova kmitočtu
///     nižší z obou frekvencí, takže při zmenšení frekvence (44,1 → 27,9 kHz) nevzniká aliasing. Jádro se normuje
///     součtem vah, takže stejnosměrná složka (unipolární vzorky POKEY) projde beze změny.
/// </summary>
internal static class KaiserResampler
{
    public static double[] Resample(IReadOnlyList<double> input, double inputRate, double outputRate, int halfTaps = 32, double beta = 8.0, double cutoffFraction = 0.95)
    {
        if (inputRate <= 0 || outputRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(outputRate), "Vzorkovací frekvence musí být kladné.");
        }

        if (input.Count == 0)
        {
            return [];
        }

        var ratio = outputRate / inputRate;
        var stretch = Math.Min(1.0, ratio);
        var cutoff = 0.5 * stretch * cutoffFraction; // cykly na vstupní vzorek
        var halfWidth = halfTaps / stretch; // vstupní vzorky
        var besselBeta = BesselI0(beta);
        var output = new double[(int) Math.Ceiling(input.Count * ratio)];
        for (var m = 0; m < output.Length; m++)
        {
            var center = m / ratio;
            var first = (int) Math.Ceiling(center - halfWidth);
            var last = (int) Math.Floor(center + halfWidth);
            double sum = 0, norm = 0;
            for (var n = first; n <= last; n++)
            {
                var u = n - center;
                var z = u / halfWidth;
                var window = BesselI0(beta * Math.Sqrt(Math.Max(0, 1 - z * z))) / besselBeta;
                var tap = 2 * cutoff * Sinc(2 * cutoff * u) * window;
                norm += tap;
                if (n >= 0 && n < input.Count)
                {
                    sum += input[n] * tap;
                }
            }

            output[m] = sum / norm;
        }

        return output;
    }

    private static double Sinc(double x) => Math.Abs(x) < 1e-12 ? 1.0 : Math.Sin(Math.PI * x) / (Math.PI * x);

    /// <summary>Modifikovaná Besselova funkce prvního druhu nultého řádu (řada).</summary>
    internal static double BesselI0(double x)
    {
        double sum = 1, term = 1;
        var half = x / 2;
        for (var k = 1; k < 50; k++)
        {
            term *= half / k * (half / k);
            sum += term;
            if (term < sum * 1e-16)
            {
                break;
            }
        }

        return sum;
    }
}
