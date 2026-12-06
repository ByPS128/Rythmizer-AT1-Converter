using AtariDrumSynthDemo2AmigaMod.Mod;
using AtariDrumSynthDemo2AmigaMod.Video;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Mod;

public sealed class StereoPlannerTests
{
    private const int HhClosed = (int) RythmizerInstrument.HhClosed;
    private const int Snare = (int) RythmizerInstrument.Snare;
    private const int BassDrum = (int) RythmizerInstrument.BassDrum;
    private const int Tom1 = (int) RythmizerInstrument.Tom1;
    private const int Tom2 = (int) RythmizerInstrument.Tom2;
    private const int Tom3 = (int) RythmizerInstrument.Tom3;
    private const int Claps = (int) RythmizerInstrument.Claps;

    /// <summary>
    ///     Pravidla dohodnutá s Petrem 6. 12. 2026 (stejná jako definice v Program.cs; ta se smí měnit, testy plánovače
    ///     proto berou vlastní kopii): cik-cak jen salvy aspoň 3 bubnů SNARE a TOM 1–3, vše ostatní uprostřed.
    /// </summary>
    private static readonly StereoRules Agreed = new(
        new HashSet<RythmizerInstrument> { RythmizerInstrument.Snare, RythmizerInstrument.Tom1, RythmizerInstrument.Tom2, RythmizerInstrument.Tom3 },
        MinimumSalvoLength: 3,
        SalvoWidth: 1.0,
        FirstSalvoStartsLeft: true,
        NextSalvoStartsOpposite: true,
        Positions: new Dictionary<RythmizerInstrument, double>());

    private static int?[] Repeat(int instrument, int count) => Enumerable.Repeat((int?) instrument, count).ToArray();

    private static StepPan?[] Plan(int?[] steps, StereoRules? rules = null) => StereoPlanner.Plan(steps, rules ?? Agreed).ToArray();

    private static double[] Positions(IEnumerable<StepPan?> pans) => pans.Select(pan => pan!.Value.Position).ToArray();

    [Fact]
    public void Plan_EverythingOutsideDrumSalvosIsCentered()
    {
        // Rytmus, pauza, 3× CLAPS (nejsou buben), dvojice tomů (krátká na salvu), osamocené tomy, BASS DRUM.
        var plan = Plan([HhClosed, BassDrum, Snare, HhClosed, null, Claps, Claps, Claps, Tom1, Tom2, BassDrum, Tom3, HhClosed, Tom1]);

        plan[4].Should().BeNull();
        plan.Where(pan => pan is not null).Should().OnlyContain(pan => pan == new StepPan(0, PanRole.Groove));
    }

    [Fact]
    public void Plan_SalvoNeedsThreeDrumsInARow()
    {
        Plan([Snare, Snare]).Should().OnlyContain(pan => pan!.Value.Role == PanRole.Groove);
        Plan([Snare, Snare, Snare]).Should().OnlyContain(pan => pan!.Value.Role == PanRole.Salvo);
    }

    [Fact]
    public void Plan_SalvoContinuesAcrossDifferentDrums()
    {
        var plan = Plan([Snare, Tom3, Tom3, Tom1, Tom2, BassDrum]);

        Positions(plan[..5]).Should().Equal(-1, 1, -1, 1, -1);
        plan[..5].Should().OnlyContain(pan => pan!.Value.Role == PanRole.Salvo);
        plan[5].Should().Be(new StepPan(0, PanRole.Groove));
    }

    [Fact]
    public void Plan_OddHitsLeftEvenRightAndNextSalvoTheOtherWayRound()
    {
        // Úvodní vír, 8× TOM 1 + 8× TOM 2 jako v demu (jedna salva), pak další vír.
        int?[] steps = [.. Repeat(Snare, 4), BassDrum, .. Repeat(Tom1, 8), .. Repeat(Tom2, 8), HhClosed, .. Repeat(Snare, 3)];

        var plan = Plan(steps);

        Positions(plan[..4]).Should().Equal(-1, 1, -1, 1);
        plan[4].Should().Be(new StepPan(0, PanRole.Groove));
        Positions(plan[5..21]).Should().Equal(Enumerable.Range(0, 16).Select(i => i % 2 == 0 ? 1.0 : -1.0));
        plan[21].Should().Be(new StepPan(0, PanRole.Groove));
        Positions(plan[22..]).Should().Equal(-1, 1, -1);
    }

    [Fact]
    public void Plan_BassDrumAndRestEndTheSalvo()
    {
        var plan = Plan([Snare, Snare, Snare, BassDrum, Tom1, Tom1, Tom1, null, Tom3, Tom3, Tom3]);

        Positions(plan[..3]).Should().Equal(-1, 1, -1);
        plan[3].Should().Be(new StepPan(0, PanRole.Groove));
        Positions(plan[4..7]).Should().Equal(1, -1, 1);
        plan[7].Should().BeNull();
        Positions(plan[8..]).Should().Equal(-1, 1, -1);
    }

    [Fact]
    public void Rules_ChangeWidthStartSideAlternationAndFixedPositions()
    {
        int?[] steps = [HhClosed, .. Repeat(Snare, 3), BassDrum, .. Repeat(Tom1, 3), HhClosed, .. Repeat(Claps, 3)];
        var rules = Agreed with
        {
            SalvoInstruments = new HashSet<RythmizerInstrument> { RythmizerInstrument.Snare, RythmizerInstrument.Tom1, RythmizerInstrument.Claps },
            SalvoWidth = 0.5,
            FirstSalvoStartsLeft = false,
            NextSalvoStartsOpposite = false,
            Positions = new Dictionary<RythmizerInstrument, double> { [RythmizerInstrument.HhClosed] = -0.3 }
        };

        var plan = Plan(steps, rules);

        plan[0].Should().Be(new StepPan(-0.3, PanRole.Groove));
        Positions(plan[1..4]).Should().Equal(0.5, -0.5, 0.5);
        plan[4].Should().Be(new StepPan(0, PanRole.Groove));

        // Další salvy začínají stejně (strany se nestřídají); CLAPS jsou v těchto pravidlech nástroj salvy.
        Positions(plan[5..8]).Should().Equal(0.5, -0.5, 0.5);
        plan[8].Should().Be(new StepPan(-0.3, PanRole.Groove));
        Positions(plan[9..]).Should().Equal(0.5, -0.5, 0.5);
    }

    [Theory]
    [InlineData("minimum")]
    [InlineData("widthAbove")]
    [InlineData("widthBelow")]
    [InlineData("position")]
    public void Rules_OutOfRangeValuesAreRejected(string problem)
    {
        var rules = problem switch
        {
            "minimum" => Agreed with { MinimumSalvoLength = 0 },
            "widthAbove" => Agreed with { SalvoWidth = 1.5 },
            "widthBelow" => Agreed with { SalvoWidth = -0.1 },
            _ => Agreed with { Positions = new Dictionary<RythmizerInstrument, double> { [RythmizerInstrument.WoodBlock] = 2 } }
        };

        var plan = () => StereoPlanner.Plan([HhClosed], rules);

        plan.Should().ThrowExactly<ArgumentException>().WithMessage("Stereo:*");
    }

    [Fact]
    public void ProgramDefinition_IsValid()
    {
        var validate = () => Program.Stereo.Validate();

        validate.Should().NotThrow();
    }

    [Fact]
    public void Plan_RejectsUnknownInstrument()
    {
        var plan = () => StereoPlanner.Plan([9], Agreed);

        plan.Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(-1.0, 64, 0)]
    [InlineData(0.0, 45, 45)]
    [InlineData(1.0, 0, 64)]
    [InlineData(-0.6, 61, 20)]
    [InlineData(2.0, 0, 64)]
    public void Volumes_KeepEqualPower(double position, int left, int right)
    {
        StereoPlanner.Volumes(position).Should().Be((left, right));
    }
}
