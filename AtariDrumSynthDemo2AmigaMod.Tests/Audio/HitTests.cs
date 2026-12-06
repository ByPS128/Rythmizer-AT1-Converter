using AtariDrumSynthDemo2AmigaMod.Audio;
using AtariDrumSynthDemo2AmigaMod.Classification;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Audio;

public sealed class HitTests
{
    private const double Period = 0.1114391;

    [Fact]
    public void HitAnalyzer_FindsOnsetAndEndOfSound()
    {
        var (_, recorded) = SignalTestData.Record(1.0, [(0.3, 0.0258, 1500, 0.45)]);
        var analyzer = new HitAnalyzer(new AudioSignal(recorded, SignalTestData.Rate), SignalEnvelope.Create(recorded), Period);

        var hit = analyzer.Analyze(2, 0.3);

        hit.Should().NotBeNull();
        hit!.OnsetIndex.Should().BeInRange((int) (0.3 * SignalTestData.Rate), (int) (0.3 * SignalTestData.Rate) + 1);
        (hit.Length * 1000.0 / SignalTestData.Rate).Should().BeInRange(25.0, 27.0);
    }

    [Fact]
    public void HitAnalyzer_ReturnsNullForSilentStep()
    {
        var (_, recorded) = SignalTestData.Record(1.0, [(0.3, 0.03, 65, 0.45)]);
        var analyzer = new HitAnalyzer(new AudioSignal(recorded, SignalTestData.Rate), SignalEnvelope.Create(recorded), Period);

        analyzer.Analyze(5, 0.6).Should().BeNull();
    }

    [Fact]
    public void Classifier_SeparatesShortLowAndLongHighSounds()
    {
        // Dva „nástroje“: krátký nízký (jako BASS DRUM) a dlouhý vyšší (jako SNARE), každý desetkrát.
        var hits = new List<(double Time, double Length, double Frequency, double Level)>();
        for (var i = 0; i < 20; i++)
        {
            hits.Add(i % 2 == 0 ? (0.2 + i * Period, 0.026, 1000, 0.45) : (0.2 + i * Period, 0.099, 3000, 0.3));
        }

        var (_, recorded) = SignalTestData.Record(3.0, hits);
        var analyzer = new HitAnalyzer(new AudioSignal(recorded, SignalTestData.Rate), SignalEnvelope.Create(recorded), Period);
        var analyzed = hits.Select((hit, i) => (Hit: analyzer.Analyze(i, hit.Time)!, Instrument: i % 2 == 0 ? 3 : 2)).ToList();
        var training = analyzed.Take(16).Select(item => (item.Hit.Features, item.Instrument)).ToList();

        // Jeden chybně označený trénovací bod (jako dosvit značky) medián střed třídy nerozhodí.
        training[0] = (training[0].Features, 2);
        var classifier = InstrumentClassifier.Train(training);

        foreach (var (hit, instrument) in analyzed.Skip(16))
        {
            var result = classifier.Classify(hit.Features);
            result.Instrument.Should().Be(instrument);
            result.Margin.Should().BeLessThan(0.5, "poměr vzdáleností k nejbližší a druhé třídě");
        }
    }

    [Fact]
    public void Classifier_RejectsWrongFeatureLength()
    {
        var classifier = InstrumentClassifier.Train([([1.0, 2.0], 0), ([3.0, 4.0], 1)]);

        var classify = () => classifier.Classify([1.0]);

        classify.Should().ThrowExactly<ArgumentException>();
    }

    [Fact]
    public void HitSimilarity_IdenticalHitsAreSameAndDoubleLevelIsSixDecibels()
    {
        var (_, recorded) = SignalTestData.Record(0.5, [(0.1, 0.06, 237, 0.45)]);
        var onset = (int) (0.1 * SignalTestData.Rate);
        var a = HitSimilarity.Describe(recorded, onset, SignalTestData.Rate);
        var doubled = HitSimilarity.Describe(recorded.Select(value => value * 2).ToArray(), onset, SignalTestData.Rate);

        HitSimilarity.SpectralDifferenceDb(a, a).Should().BeApproximately(0, 1e-9);
        HitSimilarity.EnvelopeCorrelation(a, a).Should().BeApproximately(1, 1e-9);
        HitSimilarity.SpectralDifferenceDb(a, doubled).Should().BeApproximately(20 * Math.Log10(2), 1e-3);
        HitSimilarity.EnvelopeCorrelation(a, doubled).Should().BeApproximately(1, 1e-9);
    }

    [Fact]
    public void HitSimilarity_ThrowsAtRecordingEdge()
    {
        var describe = () => HitSimilarity.Describe(new double[1000], 10, SignalTestData.Rate);

        describe.Should().ThrowExactly<ArgumentOutOfRangeException>();
    }
}
