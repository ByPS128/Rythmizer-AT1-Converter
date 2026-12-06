using AtariDrumSynthDemo2AmigaMod.Audio;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Audio;

public sealed class OnsetAndGridTests
{
    [Fact]
    public void SignalEnvelope_MarksSilenceAndSound()
    {
        var (_, recorded) = SignalTestData.Record(0.3, [(0.1, 0.05, 2000, 0.4)]);

        var envelope = SignalEnvelope.Create(recorded);

        envelope.Silent[(int) (0.05 * SignalTestData.Rate)].Should().BeTrue();
        envelope.Silent[(int) (0.12 * SignalTestData.Rate)].Should().BeFalse();
        envelope.Silent[(int) (0.2 * SignalTestData.Rate)].Should().BeTrue();
    }

    [Fact]
    public void Percentile_InterpolatesBetweenValues()
    {
        SignalEnvelope.Percentile([1, 2, 3, 4], 50).Should().Be(2.5);
        SignalEnvelope.Percentile([4, 1, 3, 2], 100).Should().Be(4);
    }

    [Fact]
    public void FindCleanOnsets_ReturnsFirstEdgeOfEachHitAfterSilence()
    {
        var (_, recorded) = SignalTestData.Record(1.0, [(0.2, 0.03, 1000, 0.4), (0.5, 0.03, 1000, 0.4)]);

        var onsets = OnsetDetector.FindCleanOnsets(SignalEnvelope.Create(recorded), SignalTestData.Rate);

        onsets.Should().HaveCount(2);
        onsets[0].Should().BeInRange((int) (0.2 * SignalTestData.Rate), (int) (0.2 * SignalTestData.Rate) + 1);
        onsets[1].Should().BeInRange((int) (0.5 * SignalTestData.Rate), (int) (0.5 * SignalTestData.Rate) + 1);
    }

    [Fact]
    public void StepGridFitter_RecoversPeriodOffsetAndVideoLead()
    {
        const double period = 0.1114391;
        const double audioStepZero = 9.921;
        const double videoLead = 0.040;
        var random = new Random(7);
        var onsets = Enumerable.Range(0, 1000)
            .Where(step => step % 7 != 3)
            .Select(step => audioStepZero + period * step + (random.NextDouble() - 0.5) * 0.004)
            .ToList();
        onsets.Add(audioStepZero + period * 500 + 0.03); // odlehlý bod (jiný děj než úder)

        // Video dává délku kroku jen přibližně a začátek o 40 ms dřív než zvuk.
        var grid = StepGridFitter.Fit(onsets, period * 1.0001, audioStepZero - videoLead, 1048);

        grid.PeriodSeconds.Should().BeApproximately(period, 1e-6);
        grid.OffsetSeconds.Should().BeApproximately(audioStepZero, 1e-3);
        grid.VideoLeadMilliseconds.Should().BeApproximately(40, 1);
        grid.ResidualMaxMilliseconds.Should().BeLessThan(2.5);
    }

    [Fact]
    public void StepGridFitter_ThrowsWithoutOnsets()
    {
        var fit = () => StepGridFitter.Fit([1.0], 0.1, 0, 10);

        fit.Should().ThrowExactly<InvalidDataException>();
    }

    [Fact]
    public void Fft_PowerSpectrumPeaksAtSineFrequency()
    {
        var signal = Enumerable.Range(0, 1024).Select(i => Math.Sin(2 * Math.PI * 64 * i / 1024)).ToArray();

        var power = Fft.PowerSpectrum(signal, 1024);

        Array.IndexOf(power, power.Max()).Should().Be(64);
        power[64].Should().BeApproximately(512.0 * 512.0, 1e-3);
    }

    [Fact]
    public void Fft_InverseRestoresSignal()
    {
        var data = Enumerable.Range(0, 16).Select(i => new System.Numerics.Complex(i % 5 - 2, 0)).ToArray();
        var copy = data.ToArray();

        Fft.Transform(data);
        Fft.Transform(data, inverse: true);

        data.Select(value => value.Real).Should().Equal(copy.Select(value => value.Real), (actual, expected) => Math.Abs(actual - expected) < 1e-9);
        data.Should().OnlyContain(value => Math.Abs(value.Imaginary) < 1e-9);
    }

    [Fact]
    public void Fft_RejectsLengthThatIsNotPowerOfTwo()
    {
        var transform = () => Fft.Transform(new System.Numerics.Complex[12]);

        transform.Should().ThrowExactly<ArgumentException>();
    }
}
