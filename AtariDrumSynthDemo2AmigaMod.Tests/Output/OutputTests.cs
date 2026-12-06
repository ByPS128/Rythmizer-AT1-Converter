using AtariDrumSynthDemo2AmigaMod.Audio;
using AtariDrumSynthDemo2AmigaMod.Classification;
using AtariDrumSynthDemo2AmigaMod.Output;
using AtariDrumSynthDemo2AmigaMod.Timeline;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Output;

public sealed class OutputTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "adsd2am-tests-" + Guid.NewGuid().ToString("N"));

    public OutputTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void TimelineCsv_RoundTripsStepsInstrumentsAndOnsets()
    {
        var steps = new List<StepDecision>
        {
            new(0, 9.921015, 2, DecisionSource.Marker, 2, new AudioClassification(1, 0.99), new Hit(0, 437517, 437617, [])),
            new(1, 10.032454, 3, DecisionSource.Audio, null, new AudioClassification(3, 0.4), new Hit(1, 442430, 443560, [])),
            new(2, 10.143893, null, DecisionSource.Silence, null, null, null)
        };
        var path = Path.Combine(_directory, "timeline.csv");

        TimelineCsv.Write(path, steps, 44100);
        var rows = TimelineCsv.Read(path);

        rows.Should().HaveCount(3);
        rows[0].Should().Be(new TimelineRow(0, 9.921015, 2, Math.Round(437517 / 44100.0, 6)));
        rows[1].Instrument.Should().Be(3);
        rows[2].Instrument.Should().BeNull();
        rows[2].OnsetSeconds.Should().BeNull();
        File.ReadAllLines(path)[1].Should().Contain("SNARE,Marker,SNARE,HH ACCENT,0.990");
    }

    [Fact]
    public void TimelineCsv_RejectsForeignFile()
    {
        var path = Path.Combine(_directory, "other.csv");
        File.WriteAllText(path, "a,b\n1,2\n");

        var read = () => TimelineCsv.Read(path);

        read.Should().ThrowExactly<InvalidDataException>();
    }

    [Fact]
    public void WavWriter_WritesUnsigned8BitSamplesWithHeader()
    {
        var path = Path.Combine(_directory, "sample.wav");

        WavWriter.WriteSigned8(path, [0, 127, -128], 27928);
        var bytes = File.ReadAllBytes(path);

        bytes[..4].Should().Equal("RIFF"u8.ToArray());
        BitConverter.ToInt32(bytes, 4).Should().Be(36 + 3);
        BitConverter.ToInt32(bytes, 24).Should().Be(27928);
        BitConverter.ToInt16(bytes, 34).Should().Be(8);
        bytes[44..].Should().Equal(128, 255, 0);
    }

    [Fact]
    public void WavWriter_WritesStereo16Bit()
    {
        var path = Path.Combine(_directory, "ab.wav");

        WavWriter.WriteFloat16(path, [0.5, -0.5], 44100, channels: 2);
        var bytes = File.ReadAllBytes(path);

        BitConverter.ToInt16(bytes, 22).Should().Be(2);
        BitConverter.ToInt32(bytes, 28).Should().Be(44100 * 4);
        BitConverter.ToInt16(bytes, 44).Should().Be(16384);
        BitConverter.ToInt16(bytes, 46).Should().Be(-16384);
    }
}
