using AtariDrumSynthDemo2AmigaMod.Audio;
using AtariDrumSynthDemo2AmigaMod.Samples;
using AtariDrumSynthDemo2AmigaMod.Tests.Audio;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Samples;

public sealed class SampleTests
{
    private const double TargetRate = 3546895.0 / 127;

    [Fact]
    public void Resample_KeepsDcLevelOfUnipolarSamples()
    {
        var input = Enumerable.Repeat(0.4, 2000).ToArray();

        var output = KaiserResampler.Resample(input, 44100, TargetRate);

        output.Should().HaveCount((int) Math.Ceiling(2000 * TargetRate / 44100));
        output[100..^100].Should().OnlyContain(value => Math.Abs(value - 0.4) < 1e-6);
    }

    [Fact]
    public void Resample_KeepsFrequencyAndAmplitudeBelowNewNyquist()
    {
        var input = Enumerable.Range(0, 44100).Select(i => Math.Sin(2 * Math.PI * 1000 * i / 44100.0)).ToArray();

        var output = KaiserResampler.Resample(input, 44100, TargetRate);

        var middle = output.Skip(1000).Take(output.Length - 2000).ToArray();
        var crossings = 0;
        for (var i = 1; i < middle.Length; i++)
        {
            if (middle[i - 1] < 0 && middle[i] >= 0)
            {
                crossings++;
            }
        }

        var seconds = middle.Length / TargetRate;
        (crossings / seconds).Should().BeInRange(998.0, 1002.0); // počet průchodů nulou v okně ±1
        middle.Max().Should().BeApproximately(1.0, 1e-2);
    }

    [Fact]
    public void Resample_RemovesContentAboveNewNyquist()
    {
        // 15 kHz je nad Nyquistem 27,9 kHz (13,96 kHz): bez filtru by se zrcadlil na 12,9 kHz.
        var input = Enumerable.Range(0, 44100).Select(i => Math.Sin(2 * Math.PI * 15000 * i / 44100.0)).ToArray();

        var output = KaiserResampler.Resample(input, 44100, TargetRate);

        var middle = output.Skip(1000).Take(output.Length - 2000).ToArray();
        var rms = Math.Sqrt(middle.Average(value => value * value));
        rms.Should().BeLessThan(0.01, "efektivní hodnota zrcadleného tónu");
    }

    [Fact]
    public void BesselI0_MatchesKnownValues()
    {
        KaiserResampler.BesselI0(0).Should().BeApproximately(1.0, 1e-12);
        KaiserResampler.BesselI0(8).Should().BeApproximately(427.56411572180474, 1e-6);
    }

    [Fact]
    public void CommonScale_MapsLargestPositiveTo127()
    {
        SampleQuantizer.CommonScale([[0, 0.2], [0.5, -0.1]]).Should().BeApproximately(254, 1e-9);
    }

    [Fact]
    public void CommonScale_LimitsByNegativePeak()
    {
        SampleQuantizer.CommonScale([[0.5, -1.0]]).Should().BeApproximately(128, 1e-9);
    }

    [Fact]
    public void CommonScale_ThrowsForSilentSamples()
    {
        var scale = () => SampleQuantizer.CommonScale([[0.0, 0.0]]);

        scale.Should().ThrowExactly<InvalidDataException>();
    }

    [Fact]
    public void ToSigned8_StartsWithSilentWordAndHasEvenLength()
    {
        var data = SampleQuantizer.ToSigned8([0.5, 1.0, -2.0], 100);

        data.Select(value => (int) value).Should().Equal(0, 0, 50, 100, -128, 0);
    }

    [Fact]
    public void Prepare_ReturnsPokeyOutputStartingAndEndingAtZero()
    {
        var (pokey, recorded) = SignalTestData.Record(0.6, [(0.2, 0.04, 1500, 0.4), (0.35, 0.03, 1500, 0.4)]);
        var signal = new AudioSignal(recorded, SignalTestData.Rate);
        var analyzer = new HitAnalyzer(signal, SignalEnvelope.Create(recorded), 0.1114391);
        var hit = analyzer.Analyze(0, 0.2)!;
        var alpha = HighPassFilter.Alpha(HighPassFilter.DefaultTimeConstantSeconds, SignalTestData.Rate);

        var candidate = SampleExtractor.Prepare(signal, hit, alpha)!;

        candidate.IsClean.Should().BeTrue();
        candidate.Data[0].Should().BeApproximately(0, 1e-9);
        candidate.Data[^1].Should().BeApproximately(0, 1e-9);

        // Tělo vzorku je přesně výstup POKEY (unipolární pulsy 0 / 0,4), ne nahrávka po horní propusti.
        var start = hit.OnsetIndex - SampleExtractor.PreRollSamples;
        var body = hit.Length - 10;
        candidate.Data.Take(body).Should().Equal(pokey.Skip(start).Take(body), (actual, expected) => Math.Abs(actual - expected) < 1e-6);
    }

    [Fact]
    public void Prepare_MarksHitThatStaysOnHighLevelAsNotClean()
    {
        // Zvuk skončí, ale výstup POKEY zůstane na úrovni 0,4 (jako když poslední puls „visí“).
        var pokey = new double[(int) (0.6 * SignalTestData.Rate)];
        SignalTestData.AddPulses(pokey, 0.2, 0.04, 1500, 0.4);
        for (var i = (int) (0.24 * SignalTestData.Rate); i < pokey.Length; i++)
        {
            pokey[i] = 0.4;
        }

        var alpha = HighPassFilter.Alpha(HighPassFilter.DefaultTimeConstantSeconds, SignalTestData.Rate);
        var recorded = HighPassFilter.Apply(pokey, alpha);
        var signal = new AudioSignal(recorded, SignalTestData.Rate);
        var hit = new HitAnalyzer(signal, SignalEnvelope.Create(recorded), 0.1114391).Analyze(0, 0.2)!;

        var candidate = SampleExtractor.Prepare(signal, hit, alpha)!;

        candidate.IsClean.Should().BeFalse();
    }

    [Fact]
    public void Prepare_ReturnsNullAtRecordingEdge()
    {
        var signal = new AudioSignal(new double[1000], SignalTestData.Rate);
        var hit = new Hit(0, 10, 500, []);

        SampleExtractor.Prepare(signal, hit, 0.9999).Should().BeNull();
    }
}
