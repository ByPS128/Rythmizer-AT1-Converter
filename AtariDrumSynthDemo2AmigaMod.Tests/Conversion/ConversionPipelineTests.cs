using AtariDrumSynthDemo2AmigaMod.Audio;
using AtariDrumSynthDemo2AmigaMod.Conversion;
using AtariDrumSynthDemo2AmigaMod.Output;
using AtariDrumSynthDemo2AmigaMod.Tests.Atari;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Conversion;

public sealed class ConversionPipelineTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "adsd2am-tests-" + Guid.NewGuid().ToString("N"));

    public ConversionPipelineTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void RunXex_WritesNamedOutputsWithoutWarnings()
    {
        var options = new ConversionOptions(InputKind.Xex, "nepoužito.mp4", RythmizerTestData.XexPath, _directory, "ffmpeg", ConversionOptions.DefaultNote);
        var log = new StringWriter();

        var exitCode = ConversionPipeline.Run(options, Program.Stereo, log);

        exitCode.Should().Be(0);
        log.ToString().Should().NotContain("POZOR").And.Contain("1246 kroků (pauz 72)");
        File.Exists(Path.Combine(_directory, "rythmizer-demo-xex.mod")).Should().BeTrue();
        File.Exists(Path.Combine(_directory, "rythmizer-demo-xex-stereo.mod")).Should().BeTrue();
        Directory.GetFiles(Path.Combine(_directory, "samples-xex"), "*.wav").Should().HaveCount(9);
        var timeline = TimelineCsv.Read(Path.Combine(_directory, "timeline-xex.csv"));
        timeline.Should().HaveCount(1246);
        timeline.Count(row => row.Instrument is null).Should().Be(72);
        timeline.Where(row => row.Instrument is not null).Should().OnlyContain(row => row.OnsetSeconds != null);
    }

    [Fact]
    public void RunXex_MissingProgramIsReported()
    {
        var options = new ConversionOptions(InputKind.Xex, "", Path.Combine(_directory, "chybí.xex"), _directory, "ffmpeg", ConversionOptions.DefaultNote);

        var run = () => ConversionPipeline.Run(options, Program.Stereo, TextWriter.Null);

        run.Should().Throw<FileNotFoundException>();
    }

    [Fact]
    public void Run_WithoutInputIsRejected()
    {
        var options = new ConversionOptions(null, "", "", _directory, "ffmpeg", ConversionOptions.DefaultNote);

        var run = () => ConversionPipeline.Run(options, Program.Stereo, TextWriter.Null);

        run.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0.0, true)]
    [InlineData(5e-5, true)]
    [InlineData(1e-3, false)]
    [InlineData(-1e-3, false)]
    public void IsSilent_AllowsOnlyRoundingNoise(double level, bool expected)
    {
        var samples = new double[1000];
        samples[500] = level;
        var audio = new AudioSignal(samples, 1000);

        ConversionPipeline.IsSilent(audio, 0.1, 0.8).Should().Be(expected);
        ConversionPipeline.IsSilent(audio, 0.6, 0.3).Should().BeTrue("mimo okno se nekontroluje");
    }
}
