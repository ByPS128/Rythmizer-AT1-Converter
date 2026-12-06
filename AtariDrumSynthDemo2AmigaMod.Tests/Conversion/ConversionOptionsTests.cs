using AtariDrumSynthDemo2AmigaMod.Conversion;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Conversion;

public sealed class ConversionOptionsTests
{
    [Fact]
    public void Parse_WithoutInputLeavesTheChoiceToTheUser()
    {
        var options = ConversionOptions.Parse([]);

        options.Should().NotBeNull();
        options!.Input.Should().BeNull();
        options.XexPath.Should().EndWith(Path.Combine("Resources", "rythmizer-at1-v2.xex"));
        options.VideoPath.Should().EndWith(Path.Combine("Resources", "demo-song.mp4"));
        options.Note.Should().Be(ConversionOptions.DefaultNote);
    }

    [Fact]
    public void Parse_ReadsAllParameters()
    {
        var options = ConversionOptions.Parse(["--input", "xex", "--xex", "a.xex", "--video", "b.mp4", "--out", "out", "--ffmpeg", "ff", "--note", "b-3"]);

        options.Should().Be(new ConversionOptions(InputKind.Xex, "b.mp4", "a.xex", "out", "ff", "B-3"));
    }

    [Theory]
    [InlineData("video", nameof(InputKind.Video))]
    [InlineData(" VIDEO ", nameof(InputKind.Video))]
    [InlineData("1", nameof(InputKind.Video))]
    [InlineData("xex", nameof(InputKind.Xex))]
    [InlineData("atari", nameof(InputKind.Xex))]
    [InlineData("2", nameof(InputKind.Xex))]
    public void ParseInput_AcceptsNamesAndMenuNumbers(string value, string expected)
    {
        ConversionOptions.ParseInput(value).Should().Be(Enum.Parse<InputKind>(expected));
    }

    [Theory]
    [InlineData("--input", "cas")]
    [InlineData("--bogus")]
    [InlineData("--xex")]
    public void Parse_RejectsUnknownOrIncompleteParameters(params string[] args)
    {
        var parse = () => ConversionOptions.Parse(args);

        parse.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Parse_HelpReturnsNull()
    {
        ConversionOptions.Parse(["--help"]).Should().BeNull();
    }

    [Theory]
    [InlineData(nameof(InputKind.Video), "rythmizer-demo-video.mod", "rythmizer-demo-video-stereo.mod", "timeline-video.csv", "samples-video")]
    [InlineData(nameof(InputKind.Xex), "rythmizer-demo-xex.mod", "rythmizer-demo-xex-stereo.mod", "timeline-xex.csv", "samples-xex")]
    // InputKind je interní, proto se do veřejné testovací metody předává jménem.
    public void OutputNames_CarryTheInput(string inputName, string mono, string stereo, string timeline, string samples)
    {
        var input = Enum.Parse<InputKind>(inputName);
        ConversionPipeline.ModFileName(input).Should().Be(mono);
        ConversionPipeline.StereoModFileName(input).Should().Be(stereo);
        ConversionPipeline.TimelineFileName(input).Should().Be(timeline);
        ConversionPipeline.SamplesDirectoryName(input).Should().Be(samples);
    }
}
