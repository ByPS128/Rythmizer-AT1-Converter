using AtariDrumSynthDemo2AmigaMod.Atari;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Atari;

public sealed class PokeyTests
{
    private const int SampleRate = 44100;
    private const int Audf1 = 0, Audc1 = 1, Audctl = 8;

    /// <summary>Jedna sekunda výstupu kanálu 1 s danými registry.</summary>
    private static float[] Play(byte audctl, byte audf, byte audc, double seconds = 1.0)
    {
        var pokey = new Pokey(SampleRate);
        pokey.Write(Audctl, audctl);
        pokey.Write(Audf1, audf);
        pokey.Write(Audc1, audc);
        pokey.RunUntil((long) (seconds * Pokey.ClockHz));
        return pokey.Output(pokey.AvailableSamples);
    }

    private static int RisingEdges(float[] samples, float threshold) =>
        samples.Zip(samples.Skip(1)).Count(pair => pair.First < threshold && pair.Second >= threshold);

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(17)]
    public void Polynomial_HasMaximalPeriodAndHalfOnes(int bits)
    {
        var period = (1 << bits) - 1;

        var ones = Enumerable.Range(0, period).Count(t => Pokey.PolyBit(bits, t) == 1);

        ones.Should().Be(1 << (bits - 1), "posuvný registr s maximální periodou má 2^(n−1) jedniček");
        Enumerable.Range(0, period).Should().OnlyContain(t => Pokey.PolyBit(bits, t) == Pokey.PolyBit(bits, t + period));
        foreach (var divisor in Enumerable.Range(1, period - 1).Where(d => period % d == 0))
        {
            Enumerable.Range(0, period).Should().Contain(t => Pokey.PolyBit(bits, t) != Pokey.PolyBit(bits, t + divisor),
                $"perioda nesmí být kratší ({divisor})");
        }
    }

    [Theory]
    [InlineData(0x00, 99, 1773447.0 / (2 * 28 * 100))] // 64 kHz: půlperioda (AUDF + 1) × 28 cyklů
    [InlineData(0x01, 9, 1773447.0 / (2 * 114 * 10))] // 15 kHz: půlperioda (AUDF + 1) × 114 cyklů
    [InlineData(0x40, 252, 1773447.0 / (2 * 256))] // kanál 1 na 1,79 MHz: půlperioda AUDF + 4 cyklů
    public void PureTone_HasFrequencyFromDividerAndClock(byte audctl, byte audf, double expectedHz)
    {
        var samples = Play(audctl, audf, 0xAF);

        // Hlasitost 15 = 0,25; střed mezi tichem a tónem 0,125.
        RisingEdges(samples, 0.125f).Should().BeCloseTo((int) Math.Round(expectedHz), 1);
    }

    [Fact]
    public void Poly5Gating_LetsThroughAboutHalfOfTheEvents()
    {
        var pure = RisingEdges(Play(0x00, 9, 0xAF), 0.125f);

        // AUDC $2F: bez bitu 7 projde jen událost, kdy je poly5 = 1 (16 z 31).
        var gated = RisingEdges(Play(0x00, 9, 0x2F), 0.125f);

        ((double) gated / pure).Should().BeInRange(0.35, 0.65);
    }

    [Fact]
    public void VolumeOnly_HoldsConstantLevel()
    {
        var samples = Play(0x00, 0, 0x1A);

        samples.Skip(100).Should().OnlyContain(value => Math.Abs(value - 10 / 60f) < 1e-4);
    }

    [Fact]
    public void Noise_AveragesHalfOfVolume()
    {
        // Jako HH CLOSED Rythmizeru (AUDF1 = 0, poly17 na 64 kHz), hlasitost 8: polovina jedniček = průměr 4/60.
        var samples = Play(0x00, 0, 0x88);

        samples.Average().Should().BeApproximately(4 / 60f, 0.004f);
        samples.Distinct().Count().Should().BeGreaterThan(1000);
    }

    [Fact]
    public void ZeroVolume_IsSilence()
    {
        Play(0x00, 10, 0xA0).Should().OnlyContain(value => value == 0);
    }

    [Fact]
    public void Output_HasRequestedRateAndRejectsUnfinishedSamples()
    {
        var pokey = new Pokey(SampleRate);
        pokey.RunUntil((long) Pokey.ClockHz);

        pokey.AvailableSamples.Should().BeCloseTo(SampleRate, 1);
        var tooMany = () => pokey.Output(pokey.AvailableSamples + 1);
        tooMany.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void LowPass_KeepsLevelAfterEdgeExactly()
    {
        var pokey = new Pokey(SampleRate);
        pokey.RunUntil((long) (0.1 * Pokey.ClockHz));
        pokey.Write(Audc1, 0x1F);
        pokey.RunUntil((long) (0.2 * Pokey.ClockHz));

        var samples = pokey.Output(pokey.AvailableSamples);

        // Filtr rozmaže hranu nejvýš o 0,73 ms na každou stranu, dál je úroveň přesná (součet jádra = 1).
        samples.Take((int) (0.098 * SampleRate)).Should().OnlyContain(value => value == 0);
        samples.Skip((int) (0.102 * SampleRate)).SkipLast(100).Should().OnlyContain(value => Math.Abs(value - 0.25f) < 1e-5);
    }

    [Theory]
    [InlineData(0x10, true)] // horní propust kanálu 2
    [InlineData(0x08, true)] // spojení kanálů 1+2
    [InlineData(0xC1, false)] // poly9, 1,79 MHz na kanálu 1, 15 kHz
    public void UnsupportedAudctlBits_AreReported(byte audctl, bool expected)
    {
        var pokey = new Pokey(SampleRate);

        pokey.Write(Audctl, audctl);

        pokey.UsedUnsupportedFeature.Should().Be(expected);
    }
}
