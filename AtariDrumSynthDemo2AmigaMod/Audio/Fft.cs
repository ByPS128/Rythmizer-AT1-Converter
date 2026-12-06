using System.Numerics;

namespace AtariDrumSynthDemo2AmigaMod.Audio;

/// <summary>Radix-2 FFT (délka musí být mocnina dvou).</summary>
internal static class Fft
{
    public static void Transform(Complex[] data, bool inverse = false)
    {
        var n = data.Length;
        if (n == 0 || (n & (n - 1)) != 0)
        {
            throw new ArgumentException("Délka FFT musí být mocnina dvou.", nameof(data));
        }

        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;
            if (i < j)
            {
                (data[i], data[j]) = (data[j], data[i]);
            }
        }

        for (var length = 2; length <= n; length <<= 1)
        {
            var angle = 2 * Math.PI / length * (inverse ? 1 : -1);
            var step = new Complex(Math.Cos(angle), Math.Sin(angle));
            for (var start = 0; start < n; start += length)
            {
                var w = Complex.One;
                for (var k = 0; k < length / 2; k++)
                {
                    var even = data[start + k];
                    var odd = data[start + k + length / 2] * w;
                    data[start + k] = even + odd;
                    data[start + k + length / 2] = even - odd;
                    w *= step;
                }
            }
        }

        if (inverse)
        {
            for (var i = 0; i < n; i++)
            {
                data[i] /= n;
            }
        }
    }

    /// <summary>Výkonové spektrum |X[k]|² pro k = 0..n/2 reálného signálu doplněného nulami na délku n.</summary>
    public static double[] PowerSpectrum(ReadOnlySpan<double> signal, int n)
    {
        if (signal.Length > n)
        {
            throw new ArgumentException("Signál je delší než délka FFT.", nameof(signal));
        }

        var data = new Complex[n];
        for (var i = 0; i < signal.Length; i++)
        {
            data[i] = new Complex(signal[i], 0);
        }

        Transform(data);
        var power = new double[n / 2 + 1];
        for (var k = 0; k < power.Length; k++)
        {
            power[k] = data[k].Real * data[k].Real + data[k].Imaginary * data[k].Imaginary;
        }

        return power;
    }

    public static int NextPowerOfTwo(int value)
    {
        var n = 1;
        while (n < value)
        {
            n <<= 1;
        }

        return n;
    }

    /// <summary>Hannovo okno délky n (symetrické, jako numpy.hanning).</summary>
    public static double[] Hann(int n)
    {
        var window = new double[n];
        if (n == 1)
        {
            window[0] = 1;
            return window;
        }

        for (var i = 0; i < n; i++)
        {
            window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1));
        }

        return window;
    }
}
