using AtariDrumSynthDemo2AmigaMod.Audio;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Audio;

public sealed class HighPassFilterTests
{
    private static readonly double Alpha = HighPassFilter.Alpha(0.158, SignalTestData.Rate);

    [Fact]
    public void Invert_RestoresPokeyOutputFromRecording()
    {
        var (pokey, recorded) = SignalTestData.Record(0.5, [(0.1, 0.06, 237, 0.45), (0.25, 0.03, 65, 0.4)]);
        recorded = HighPassFilter.Apply(pokey, Alpha);

        var restored = HighPassFilter.Invert(recorded, Alpha);

        for (var i = 0; i < pokey.Length; i++)
        {
            Assert.Equal(pokey[i], restored[i], 9);
        }
    }

    [Fact]
    public void Apply_RemovesDcWithTimeConstant()
    {
        var step = Enumerable.Repeat(1.0, SignalTestData.Rate).ToArray();
        step[0] = 0;

        var output = HighPassFilter.Apply(step, Alpha);

        // Po skoku na 1 klesne výstup za jednu časovou konstantu na 1/e.
        var tauIndex = (int) (0.158 * SignalTestData.Rate);
        Assert.Equal(Math.Exp(-1), output[tauIndex + 1], 3);
    }

    [Fact]
    public void EstimateTimeConstant_FindsTauFromDecaysAfterSounds()
    {
        var hits = Enumerable.Range(0, 20).Select(i => (0.2 + i * 0.25, 0.03, 100.0, 0.45));
        var (_, recorded) = SignalTestData.Record(5.5, hits);
        var signal = new AudioSignal(recorded, SignalTestData.Rate);

        var (tau, measurements) = HighPassFilter.EstimateTimeConstant(signal, SignalEnvelope.Create(recorded));

        Assert.True(measurements >= 10, $"měření: {measurements}");
        Assert.Equal(HighPassFilter.DefaultTimeConstantSeconds, tau, 3);
    }

    [Fact]
    public void EstimateTimeConstant_FallsBackToDefaultWithoutDecays()
    {
        var noise = new double[SignalTestData.Rate];
        var random = new Random(3);
        for (var i = 0; i < noise.Length; i++)
        {
            noise[i] = random.NextDouble() - 0.5;
        }

        var (tau, measurements) = HighPassFilter.EstimateTimeConstant(new AudioSignal(noise, SignalTestData.Rate), SignalEnvelope.Create(noise));

        Assert.Equal(0, measurements);
        Assert.Equal(HighPassFilter.DefaultTimeConstantSeconds, tau);
    }
}
