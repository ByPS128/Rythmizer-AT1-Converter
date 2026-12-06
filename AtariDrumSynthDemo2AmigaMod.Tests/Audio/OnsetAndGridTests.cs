using AtariDrumSynthDemo2AmigaMod.Audio;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Audio;

public sealed class OnsetAndGridTests
{
    [Fact]
    public void SignalEnvelope_MarksSilenceAndSound()
    {
        var (_, recorded) = SignalTestData.Record(0.3, [(0.1, 0.05, 2000, 0.4)]);

        var envelope = SignalEnvelope.Create(recorded);

        Assert.True(envelope.Silent[(int) (0.05 * SignalTestData.Rate)]);
        Assert.False(envelope.Silent[(int) (0.12 * SignalTestData.Rate)]);
        Assert.True(envelope.Silent[(int) (0.2 * SignalTestData.Rate)]);
    }

    [Fact]
    public void Percentile_InterpolatesBetweenValues()
    {
        Assert.Equal(2.5, SignalEnvelope.Percentile([1, 2, 3, 4], 50));
        Assert.Equal(4, SignalEnvelope.Percentile([4, 1, 3, 2], 100));
    }

    [Fact]
    public void FindCleanOnsets_ReturnsFirstEdgeOfEachHitAfterSilence()
    {
        var (_, recorded) = SignalTestData.Record(1.0, [(0.2, 0.03, 1000, 0.4), (0.5, 0.03, 1000, 0.4)]);

        var onsets = OnsetDetector.FindCleanOnsets(SignalEnvelope.Create(recorded), SignalTestData.Rate);

        Assert.Equal(2, onsets.Count);
        Assert.InRange(onsets[0], (int) (0.2 * SignalTestData.Rate), (int) (0.2 * SignalTestData.Rate) + 1);
        Assert.InRange(onsets[1], (int) (0.5 * SignalTestData.Rate), (int) (0.5 * SignalTestData.Rate) + 1);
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

        Assert.Equal(period, grid.PeriodSeconds, 6);
        Assert.Equal(audioStepZero, grid.OffsetSeconds, 3);
        Assert.Equal(40, grid.VideoLeadMilliseconds, 0);
        Assert.True(grid.ResidualMaxMilliseconds < 2.5);
    }

    [Fact]
    public void StepGridFitter_ThrowsWithoutOnsets()
    {
        Assert.Throws<InvalidDataException>(() => StepGridFitter.Fit([1.0], 0.1, 0, 10));
    }

    [Fact]
    public void Fft_PowerSpectrumPeaksAtSineFrequency()
    {
        var signal = Enumerable.Range(0, 1024).Select(i => Math.Sin(2 * Math.PI * 64 * i / 1024)).ToArray();

        var power = Fft.PowerSpectrum(signal, 1024);

        Assert.Equal(64, Array.IndexOf(power, power.Max()));
        Assert.Equal(512.0 * 512.0, power[64], 3);
    }

    [Fact]
    public void Fft_InverseRestoresSignal()
    {
        var data = Enumerable.Range(0, 16).Select(i => new System.Numerics.Complex(i % 5 - 2, 0)).ToArray();
        var copy = data.ToArray();

        Fft.Transform(data);
        Fft.Transform(data, inverse: true);

        for (var i = 0; i < data.Length; i++)
        {
            Assert.Equal(copy[i].Real, data[i].Real, 9);
            Assert.Equal(0, data[i].Imaginary, 9);
        }
    }

    [Fact]
    public void Fft_RejectsLengthThatIsNotPowerOfTwo()
    {
        Assert.Throws<ArgumentException>(() => Fft.Transform(new System.Numerics.Complex[12]));
    }
}
