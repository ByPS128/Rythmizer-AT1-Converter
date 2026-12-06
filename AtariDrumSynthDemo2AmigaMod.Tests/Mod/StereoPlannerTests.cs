using AtariDrumSynthDemo2AmigaMod.Mod;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Mod;

public sealed class StereoPlannerTests
{
    private const int HhClosed = 0;
    private const int Snare = 2;
    private const int BassDrum = 3;
    private const int Tom1 = 4;
    private const int Tom2 = 5;
    private const int Tom3 = 6;
    private const int Claps = 8;

    private static int?[] Repeat(int instrument, int count) => Enumerable.Repeat((int?) instrument, count).ToArray();

    private static StepPan?[] Plan(int?[] steps) => StereoPlanner.Plan(steps).ToArray();

    [Fact]
    public void Plan_GrooveIsCentered()
    {
        var plan = Plan([HhClosed, BassDrum, Snare, HhClosed, null, BassDrum, Claps, HhClosed]);

        Assert.All(plan.Where(pan => pan is not null), pan => Assert.Equal(new StepPan(0, PanRole.Groove), pan));
        Assert.Null(plan[4]);
    }

    [Fact]
    public void Plan_SalvosSweepAcrossAndAlternateDirection()
    {
        // Úvodní vír a pak 8× TOM 1 + 8× TOM 2 (jako v demu): zprava doleva, zleva doprava, zprava doleva.
        int?[] steps = [.. Repeat(Snare, 4), BassDrum, .. Repeat(Tom1, 8), .. Repeat(Tom2, 8), HhClosed];

        var plan = Plan(steps);

        Assert.Equal([1.0, Math.Round(1.0 / 3, 9), Math.Round(-1.0 / 3, 9), -1.0], plan[..4].Select(pan => Math.Round(pan!.Value.Position, 9)));
        Assert.Equal(PanRole.Groove, plan[4]!.Value.Role);
        Assert.Equal(-1.0, plan[5]!.Value.Position, 9);
        Assert.Equal(1.0, plan[12]!.Value.Position, 9);
        Assert.Equal(1.0, plan[13]!.Value.Position, 9);
        Assert.Equal(-1.0, plan[20]!.Value.Position, 9);
        Assert.All(plan[5..21], pan => Assert.Equal(PanRole.Salvo, pan!.Value.Role));

        // Přejezd je plynulý: poloha se v salvě mění monotónně.
        var tom1 = plan[5..13].Select(pan => pan!.Value.Position).ToList();
        Assert.Equal(tom1.OrderBy(position => position), tom1);
    }

    [Fact]
    public void Plan_FillWithoutSalvoAlternatesStartingLeft()
    {
        var plan = Plan([BassDrum, Snare, Tom1, Snare, Tom3, BassDrum]);

        Assert.Equal([-1.0, 1.0, -1.0, 1.0], plan[1..5].Select(pan => pan!.Value.Position));
        Assert.All(plan[1..5], pan => Assert.Equal(PanRole.Alternate, pan!.Value.Role));
    }

    [Fact]
    public void Plan_AlternationContinuesOppositeToEndOfPreviousSalvo()
    {
        // Salva zprava doleva skončí vlevo, další úder přechodu jde doprava.
        var plan = Plan([.. Repeat(Tom2, 4), Snare, Tom3]);

        Assert.Equal(-1.0, plan[3]!.Value.Position, 9);
        Assert.Equal(new StepPan(1, PanRole.Alternate), plan[4]);
        Assert.Equal(new StepPan(-1, PanRole.Alternate), plan[5]);
    }

    [Fact]
    public void Plan_IsolatedTomsSitLikeOnDrumKit()
    {
        var plan = Plan([BassDrum, Tom1, Tom1, BassDrum, Tom2, BassDrum, Tom3, Tom3]);

        Assert.Equal(new StepPan(-StereoPlanner.KitTomPan, PanRole.KitTom), plan[1]);
        Assert.Equal(new StepPan(-StereoPlanner.KitTomPan, PanRole.KitTom), plan[2]);
        Assert.Equal(new StepPan(0, PanRole.KitTom), plan[4]);
        Assert.Equal(new StepPan(StereoPlanner.KitTomPan, PanRole.KitTom), plan[6]);
        Assert.Equal(new StepPan(StereoPlanner.KitTomPan, PanRole.KitTom), plan[7]);
    }

    [Fact]
    public void Plan_RejectsUnknownInstrument()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => StereoPlanner.Plan([9]));
    }

    [Theory]
    [InlineData(-1.0, 64, 0)]
    [InlineData(0.0, 45, 45)]
    [InlineData(1.0, 0, 64)]
    [InlineData(-0.6, 61, 20)]
    [InlineData(2.0, 0, 64)]
    public void Volumes_KeepEqualPower(double position, int left, int right)
    {
        Assert.Equal((left, right), StereoPlanner.Volumes(position));
    }
}
