using AtariDrumSynthDemo2AmigaMod.Timeline;
using AtariDrumSynthDemo2AmigaMod.Video;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Timeline;

public sealed class VideoStepTimelineTests
{
    private static FrameObservation Frame(int index, int? step, params int[] litRows)
    {
        var lit = new bool[RythmizerScreen.MarkerRowCount];
        foreach (var row in litRows)
        {
            lit[row] = true;
        }

        return new FrameObservation(index, step, lit);
    }

    /// <summary>
    ///     Titulek (bez počítadla), RECORD (0, bez značky), pak kroky po 3 snímcích:
    ///     krok 0 SNARE, krok 1 SNARE (značka svítí dál), krok 2 jen dosvit SNARE v 1. snímku a pak HH CLOSED,
    ///     kroky 3 a 4 bez značky (například krátký zvuk, který video nezachytilo).
    /// </summary>
    private static List<FrameObservation> Frames() =>
    [
        Frame(0, null),
        Frame(1, 0),
        Frame(2, 0),
        Frame(3, 0, 2),
        Frame(4, 0, 2),
        Frame(5, 0, 2),
        Frame(6, 1, 2),
        Frame(7, 1, 2),
        Frame(8, 1, 2),
        Frame(9, 2, 2),
        Frame(10, 2, 0),
        Frame(11, 2),
        Frame(12, 3),
        Frame(13, 3),
        Frame(14, 3),
        Frame(15, 4),
        Frame(16, 4),
        Frame(17, 4)
    ];

    [Fact]
    public void Build_FindsStepStartsFromCounterAndStepZeroFromMarker()
    {
        var timeline = VideoStepTimeline.Build(Frames());

        timeline.Steps.Select(step => step.Number).Should().Equal(0, 1, 2, 3, 4);
        timeline.Steps.Select(step => step.StartFrame).Should().Equal(3, 6, 9, 12, 15);
        timeline.Steps.Select(step => step.FrameCount).Should().Equal(3, 3, 3, 3, 3);
        timeline.FramesPerStep.Should().BeApproximately(3.0, 1e-6);
        timeline.FirstStepFrame.Should().BeApproximately(3.0, 1e-6);
        timeline.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void Build_CountsContinuingMarkerButIgnoresCarryOverInFirstFrame()
    {
        var steps = VideoStepTimeline.Build(Frames()).Steps;

        steps[0].MarkerRow.Should().Be(2); // nově rozsvícená
        steps[1].MarkerRow.Should().Be(2); // vír: svítí i mimo první snímek kroku
        steps[2].MarkerRow.Should().Be(0); // dosvit SNARE se nepočítá, rozhoduje HH CLOSED
        steps[3].MarkerRow.Should().BeNull();
        steps[4].MarkerRow.Should().BeNull();
    }

    [Fact]
    public void Build_InterpolatesMissingStepAndWarns()
    {
        // Krok trvá 2 snímky; počítadlo hodnotu 2 nezobrazilo (snímky 4 a 5 ukazují ještě 1).
        var frames = new List<FrameObservation>
        {
            Frame(0, 0, 3), Frame(1, 0), Frame(2, 1), Frame(3, 1), Frame(4, 1), Frame(5, 1), Frame(6, 3), Frame(7, 3), Frame(8, 4), Frame(9, 4)
        };

        var timeline = VideoStepTimeline.Build(frames);

        timeline.Steps.Select(step => step.Number).Should().Equal(0, 1, 2, 3, 4);
        timeline.Steps[2].StartFrame.Should().Be(4);
        timeline.Warnings.Should().Contain(warning => warning.Contains("skočilo z 1 na 3"));
    }

    [Fact]
    public void Build_ThrowsWithoutCounterChanges()
    {
        var frames = new List<FrameObservation> { Frame(0, null), Frame(1, 0), Frame(2, 0) };

        var build = () => VideoStepTimeline.Build(frames);

        build.Should().ThrowExactly<InvalidDataException>();
    }
}
