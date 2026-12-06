using System.Numerics;
using System.Runtime.InteropServices;
using AtariDrumSynthDemo2AmigaMod.Samples;

namespace AtariDrumSynthDemo2AmigaMod.Atari;

/// <summary>
///     Zvuková část čipu POKEY (PAL, 1 773 447 Hz), přesně tolik, kolik potřebuje Rythmizer a podobné programy:
///     <list type="bullet">
///         <item>Čtyři kanály: dělič se plní hodnotou AUDF + 1 a odečítá se taktem 64 kHz (každých 28 cyklů) nebo
///         15 kHz (každých 114 cyklů, AUDCTL bit 0); kanály 1 a 3 mohou běžet na 1,79 MHz (AUDCTL bity 6 a 5,
///         perioda AUDF + 4). Při podtečení děliče přijde „událost“ kanálu.</item>
///         <item>Událost podle AUDC bitů 7–5: bez bitu 7 jen když je poly5 = 1 (hradlování); bit 5 = čistý tón
///         (výstup se překlopí), jinak bit 6 = vzorek poly4, jinak vzorek poly17 (poly9 při AUDCTL bit 7).</item>
///         <item>Polynomy běží volně na 1,79 MHz od zapnutí, dělič je jen vzorkuje (proto šum zní podle výšky jinak);
///         jejich výstup v cyklu t je předpočítaná tabulka [t mod perioda].</item>
///         <item>AUDC bit 4 = volume only: výstup je stále na hlasitosti. Hlasitost = AUDC bity 3–0.</item>
///         <item>Spojování kanálů a horní propusti (AUDCTL bity 4–1) se neemulují; když je program zapne, nastaví se
///         příznak <see cref="UsedUnsupportedFeature" />.</item>
///     </list>
///     Výstup je unipolární součet kanálů (0 až 60), dělený 60: stejně jako skutečný POKEY i atari800 bez horní propusti.
///     Mezi tiknutími děliče se úroveň nemění, takže se počítá po tiknutích (64 kHz / 15 kHz), ne po cyklech.
///     Převod na výstupní frekvenci: průměr úrovně za 1/4 výstupního vzorku, pak dolní propust (okenní sinc, Kaiser)
///     s mezí 0,95 × Nyquist a decimace 4:1. Bez propusti by se šum hi-hatu z 64 kHz zrcadlil do slyšitelného pásma
///     (ověřeno proti atari800 s enginem MZPOKEY, který filtruje se stejnou mezí).
/// </summary>
internal sealed class Pokey
{
    public const double ClockHz = 1773447;
    public const int Clock64KhzCycles = 28;
    public const int Clock15KhzCycles = 114;

    /// <summary>Kolikrát hustěji se úroveň vzorkuje před dolní propustí.</summary>
    public const int Oversampling = 4;

    private const int FilterHalfLength = 128;
    private const double FilterCutoffFraction = 0.95;
    private const double FilterKaiserBeta = 8.0;

    private static readonly byte[] Poly4 = PolyBits(4, 0x0C);
    private static readonly byte[] Poly5 = PolyBits(5, 0x14);
    private static readonly byte[] Poly9 = PolyBits(9, 0x110);
    private static readonly byte[] Poly17 = PolyBits(17, 0x12000);

    private readonly int[] _audf = new int[4];
    private readonly int[] _audc = new int[4];
    private readonly int[] _divider = [1, 1, 1, 1];
    private readonly bool[] _output = new bool[4];
    private int _audctl;
    private int _level;

    private readonly List<float> _levels = [];
    private readonly double _cyclesPerLevel;
    private double _nextLevelAt;
    private double _accumulator;
    private long _accumulated;
    private long _cycle;

    public Pokey(int sampleRate)
    {
        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate), "Vzorkovací frekvence musí být kladná.");
        }

        SampleRate = sampleRate;
        _cyclesPerLevel = ClockHz / (sampleRate * Oversampling);
        _nextLevelAt = _cyclesPerLevel;
    }

    /// <summary>Výstupní vzorkovací frekvence.</summary>
    public int SampleRate { get; }

    /// <summary>Program zapnul spojení kanálů nebo horní propust, které emulace neumí.</summary>
    public bool UsedUnsupportedFeature { get; private set; }

    /// <summary>Kolik cyklů 1,79 MHz už POKEY odběhl.</summary>
    public long Cycle => _cycle;

    /// <summary>Kolik výstupních vzorků je hotových (bez dozvuku filtru na konci).</summary>
    public int AvailableSamples => _levels.Count / Oversampling;

    /// <summary>
    ///     Prvních <paramref name="count" /> vzorků výstupu (0 až 1). Filtr za koncem dosud odběhnutého času počítá
    ///     s poslední úrovní; vzorky blízko konce proto chtějte až po doběhnutí o délku filtru dál.
    /// </summary>
    public float[] Output(int count)
    {
        if (count < 0 || count > AvailableSamples)
        {
            throw new ArgumentOutOfRangeException(nameof(count), $"Hotových je {AvailableSamples} vzorků.");
        }

        var taps = FilterTaps.Value;
        var levels = CollectionsMarshal.AsSpan(_levels);
        var last = levels.Length == 0 ? 0f : levels[^1];
        var output = new float[count];
        for (var m = 0; m < count; m++)
        {
            // Střed filtru na čtveřici úrovní, ze kterých vzniká výstupní vzorek m.
            var first = m * Oversampling + Oversampling / 2 - FilterHalfLength;
            if (first >= 0 && first + taps.Length <= levels.Length)
            {
                output[m] = Dot(levels.Slice(first, taps.Length), taps);
                continue;
            }

            double sum = 0;
            for (var k = 0; k < taps.Length; k++)
            {
                var index = first + k;
                var level = index < 0 ? 0f : index < levels.Length ? levels[index] : last;
                sum += taps[k] * level;
            }

            output[m] = (float) sum;
        }

        return output;
    }

    /// <summary>Jádro dolní propusti: okenní sinc s Kaiserovým oknem, součet 1 (stejnosměrná složka projde).</summary>
    private static readonly Lazy<float[]> FilterTaps = new(() =>
    {
        var cutoff = FilterCutoffFraction * 0.5 / Oversampling; // cykly na úroveň
        var taps = new double[2 * FilterHalfLength + 1];
        var bessel = KaiserResampler.BesselI0(FilterKaiserBeta);
        for (var k = 0; k < taps.Length; k++)
        {
            var u = k - FilterHalfLength;
            var z = u / (double) (FilterHalfLength + 1);
            var window = KaiserResampler.BesselI0(FilterKaiserBeta * Math.Sqrt(1 - z * z)) / bessel;
            var sinc = u == 0 ? 1.0 : Math.Sin(2 * Math.PI * cutoff * u) / (2 * Math.PI * cutoff * u);
            taps[k] = 2 * cutoff * sinc * window;
        }

        var norm = taps.Sum();
        return taps.Select(tap => (float) (tap / norm)).ToArray();
    });

    private static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var vectors = Vector<float>.Count;
        var sum = Vector<float>.Zero;
        var i = 0;
        for (; i <= a.Length - vectors; i += vectors)
        {
            sum += new Vector<float>(a.Slice(i, vectors)) * new Vector<float>(b.Slice(i, vectors));
        }

        var result = Vector.Sum(sum);
        for (; i < a.Length; i++)
        {
            result += a[i] * b[i];
        }

        return result;
    }

    /// <summary>Výstup polynomu poly4/5/9/17 v cyklu <paramref name="cycle" /> (pro testy).</summary>
    internal static int PolyBit(int bits, long cycle) => bits switch
    {
        4 => Poly4[cycle % Poly4.Length],
        5 => Poly5[cycle % Poly5.Length],
        9 => Poly9[cycle % Poly9.Length],
        17 => Poly17[cycle % Poly17.Length],
        _ => throw new ArgumentOutOfRangeException(nameof(bits))
    };

    /// <summary>Zápis do registru $D200 + <paramref name="register" /> (0–8 = AUDF1, AUDC1 … AUDC4, AUDCTL).</summary>
    public void Write(int register, byte value)
    {
        switch (register)
        {
            case >= 0 and <= 7 when register % 2 == 0:
                _audf[register / 2] = value;
                break;
            case >= 0 and <= 7:
                _audc[register / 2] = value;
                UpdateLevel();
                break;
            case 8:
                _audctl = value;
                if ((value & 0x1E) != 0)
                {
                    UsedUnsupportedFeature = true;
                }

                break;
        }
    }

    /// <summary>Nechá POKEY běžet do zadaného cyklu a mezitím vzorkuje výstup.</summary>
    public void RunUntil(long cycle)
    {
        while (_cycle < cycle)
        {
            var fast = (_audctl & 0x60) != 0;
            var basePeriod = (_audctl & 0x01) != 0 ? Clock15KhzCycles : Clock64KhzCycles;

            // Další tiknutí: s kanálem na 1,79 MHz každý cyklus, jinak nejbližší násobek obou prescalerů.
            long nextTick;
            if (fast)
            {
                nextTick = _cycle + 1;
            }
            else
            {
                var next64 = (_cycle / Clock64KhzCycles + 1) * Clock64KhzCycles;
                var next15 = (_cycle / Clock15KhzCycles + 1) * Clock15KhzCycles;
                nextTick = basePeriod == Clock64KhzCycles ? next64 : next15;
            }

            var nextLevel = (long) Math.Ceiling(_nextLevelAt);
            var stop = Math.Min(Math.Min(nextTick, nextLevel), cycle);
            var span = stop - _cycle;
            _accumulator += (double) _level * span;
            _accumulated += span;
            _cycle = stop;

            if (_cycle >= _nextLevelAt)
            {
                _levels.Add((float) (_accumulator / _accumulated / 60.0));
                _accumulator = 0;
                _accumulated = 0;
                _nextLevelAt += _cyclesPerLevel;
            }

            if (_cycle != nextTick)
            {
                continue;
            }

            var baseTick = fast ? _cycle % basePeriod == 0 : true;
            for (var channel = 0; channel < 4; channel++)
            {
                var fastClock = (channel == 0 && (_audctl & 0x40) != 0) || (channel == 2 && (_audctl & 0x20) != 0);
                if (!fastClock && !baseTick)
                {
                    continue;
                }

                if (--_divider[channel] > 0)
                {
                    continue;
                }

                _divider[channel] = fastClock ? _audf[channel] + 4 : _audf[channel] + 1;
                Event(channel);
            }
        }
    }

    private void Event(int channel)
    {
        var audc = _audc[channel];
        if ((audc & 0x80) == 0 && Poly5[_cycle % Poly5.Length] == 0)
        {
            return;
        }

        bool output;
        if ((audc & 0x20) != 0)
        {
            output = !_output[channel];
        }
        else if ((audc & 0x40) != 0)
        {
            output = Poly4[_cycle % Poly4.Length] != 0;
        }
        else
        {
            output = ((_audctl & 0x80) != 0 ? Poly9[_cycle % Poly9.Length] : Poly17[_cycle % Poly17.Length]) != 0;
        }

        if (output != _output[channel])
        {
            _output[channel] = output;
            UpdateLevel();
        }
    }

    private void UpdateLevel()
    {
        var level = 0;
        for (var channel = 0; channel < 4; channel++)
        {
            var audc = _audc[channel];
            if ((audc & 0x10) != 0 || _output[channel])
            {
                level += audc & 0x0F;
            }
        }

        _level = level;
    }

    /// <summary>
    ///     Výstupní bit lineárního posuvného registru (Galoisův tvar, maximální perioda 2^n − 1) po t posunech od
    ///     stavu „samé jedničky“: polynomy POKEY běží od zapnutí stroje.
    /// </summary>
    private static byte[] PolyBits(int bits, int mask)
    {
        var period = (1 << bits) - 1;
        var table = new byte[period];
        var state = period;
        for (var i = 0; i < period; i++)
        {
            table[i] = (byte) (state & 1);
            state = (state >> 1) ^ (-(state & 1) & mask);
        }

        return table;
    }
}
