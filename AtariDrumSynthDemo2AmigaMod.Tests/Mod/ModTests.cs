using AtariDrumSynthDemo2AmigaMod.Mod;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Mod;

public sealed class ModTests
{
    [Fact]
    public void ProTracker_PeriodsAndRates()
    {
        ProTracker.PeriodOf("A-3").Should().Be(127);
        ProTracker.PeriodOf("B-3").Should().Be(113);
        ProTracker.PeriodOf("C-2").Should().Be(428);
        var unknownNote = () => ProTracker.PeriodOf("H-3");
        unknownNote.Should().ThrowExactly<ArgumentException>();
        ProTracker.SampleRateForPeriod(127).Should().BeApproximately(27928.31, 1e-2);
        ProTracker.PeriodOf("A-3").Should().BeGreaterOrEqualTo(ProTracker.MinimumHardwarePeriod);
    }

    [Fact]
    public void ProTracker_TickUsesIntegerCiaTimer()
    {
        // 1773447 / 125 = 14187 (celočíselně) tiků CIA po 1/709379 s.
        ProTracker.TickSeconds(125).Should().BeApproximately(14187 / 709379.0, 1e-12);
    }

    [Fact]
    public void ChooseTempo_FindsSpeed7Bpm157ForRythmizerStep()
    {
        var (speed, bpm, row) = ProTracker.ChooseTempo(0.1114391);

        speed.Should().Be(7);
        bpm.Should().Be(157);
        (row / 0.1114391 - 1).Should().BeInRange(0, 0.0002); // +0,016 %, za 1047 kroků +18 ms
    }

    [Fact]
    public void ChooseTempo_ReturnsExactDefaultTempo()
    {
        var (speed, bpm, _) = ProTracker.ChooseTempo(6 * ProTracker.TickSeconds(125));

        speed.Should().Be(6);
        bpm.Should().Be(125);
    }

    [Fact]
    public void ChooseTempo_RejectsNonPositiveRow()
    {
        var choose = () => ProTracker.ChooseTempo(0);

        choose.Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    private static ModModule TinyModule()
    {
        var module = new ModModule { Title = "Test" };
        module.Samples.Add(new ModSample("KICK", [0, 0, 10, -10], FineTune: -1));
        var pattern = new ModPattern();
        pattern.Cells[0, 0] = new ModCell(1, 127, 0, 0);
        pattern.Cells[0, 1] = new ModCell(0, 0, 0xF, 7);
        pattern.Cells[63, 3] = new ModCell(0, 0, 0xF, 157);
        module.Patterns.Add(pattern);
        module.Orders.Add(0);
        return module;
    }

    private static byte[] Write(ModModule module)
    {
        using var stream = new MemoryStream();
        ModWriter.Write(module, stream);
        return stream.ToArray();
    }

    [Fact]
    public void Write_ProducesProTrackerLayout()
    {
        var bytes = Write(TinyModule());

        bytes.Should().HaveCount(1084 + 1024 + 4);
        bytes[..4].Should().Equal("Test"u8.ToArray());
        bytes[4..20].Should().OnlyContain(value => value == 0);

        // Hlavička vzorku 1: jméno, délka 2 slova, jemné ladění −1 = 0x0F, hlasitost 64, smyčka 0 / 1 slovo.
        bytes[20..24].Should().Equal("KICK"u8.ToArray());
        bytes[42..50].Should().Equal(0, 2, 0x0F, 64, 0, 0, 0, 1);

        // Prázdný vzorek 2: nulová délka a hlasitost, délka smyčky 1 slovo.
        bytes[72..80].Should().Equal(0, 0, 0, 0, 0, 0, 0, 1);

        bytes[950].Should().Be(1);
        bytes[951].Should().Be(127);
        bytes[952].Should().Be(0);
        bytes[1080..1084].Should().Equal("M.K."u8.ToArray());

        // Řádek 0: kanál 1 nota (vzorek 1, perioda 127), kanál 2 efekt F07; řádek 63 kanál 4 efekt F9D.
        bytes[1084..1088].Should().Equal(0x00, 127, 0x10, 0x00);
        bytes[1088..1092].Should().Equal(0x00, 0x00, 0x0F, 0x07);
        bytes[(1084 + 63 * 16 + 12)..(1084 + 64 * 16)].Should().Equal(0x00, 0x00, 0x0F, 157);

        bytes[^4..].Should().Equal(0, 0, 10, 0xF6);
    }

    [Fact]
    public void Write_EncodesHighSampleNumberAndPeriodNibbles()
    {
        var module = TinyModule();
        for (var i = 0; i < 18; i++)
        {
            module.Samples.Add(new ModSample($"S{i}", [0, 0]));
        }

        module.Patterns[0].Cells[1, 2] = new ModCell(19, 856, 0xC, 0x40);

        var bytes = Write(module);

        var cell = 1084 + 16 + 8;
        bytes[cell..(cell + 4)].Should().Equal(0x10 | 0x03, 0x58, 0x30 | 0x0C, 0x40);
    }

    [Theory]
    [InlineData("title")]
    [InlineData("oddSample")]
    [InlineData("volume")]
    [InlineData("noPattern")]
    [InlineData("badOrder")]
    [InlineData("unusedLastPattern")]
    [InlineData("missingSample")]
    public void Validate_RejectsInvalidModule(string problem)
    {
        var module = TinyModule();
        switch (problem)
        {
            case "title":
                module = new ModModule { Title = "Tenhle název je moc dlouhý" };
                module.Patterns.Add(new ModPattern());
                module.Orders.Add(0);
                break;
            case "oddSample":
                module.Samples[0] = new ModSample("ODD", [0, 0, 1]);
                break;
            case "volume":
                module.Samples[0] = new ModSample("LOUD", [0, 0], Volume: 65);
                break;
            case "noPattern":
                module.Patterns.Clear();
                break;
            case "badOrder":
                module.Orders[0] = 1;
                break;
            case "unusedLastPattern":
                module.Patterns.Add(new ModPattern());
                break;
            case "missingSample":
                module.Patterns[0].Cells[5, 0] = new ModCell(2, 127, 0, 0);
                break;
        }

        var validate = () => ModWriter.Validate(module);

        validate.Should().ThrowExactly<InvalidOperationException>();
    }

    [Fact]
    public void Build_MonoPutsEveryHitToCenterOfBothChannels()
    {
        var samples = new List<ModSample> { new("A", [0, 0]), new("B", [0, 0]) };
        var steps = Enumerable.Range(0, 65).Select(step => step switch { 0 => 0, 2 => (int?) 1, 64 => 1, _ => null }).ToList();

        var module = ModBuilder.Build(new SongDescription("Song", samples, steps, 127, 7, 157));

        var center = new ModCell(1, 127, ModBuilder.EffectSetVolume, 45);
        module.Patterns.Should().HaveCount(2);
        module.Orders.Should().Equal(0, 1);
        module.Patterns[0].Cells[0, ModBuilder.LeftChannel].Should().Be(center);
        module.Patterns[0].Cells[0, ModBuilder.RightChannel].Should().Be(center);
        module.Patterns[0].Cells[1, ModBuilder.LeftChannel].Should().Be(default(ModCell));
        module.Patterns[0].Cells[1, ModBuilder.RightChannel].Should().Be(default(ModCell));
        module.Patterns[0].Cells[2, ModBuilder.LeftChannel].Should().Be(center with { Sample = 2 });
        module.Patterns[1].Cells[0, ModBuilder.RightChannel].Should().Be(center with { Sample = 2 });
        module.Patterns[0].Cells[0, ModBuilder.SpeedChannel].Should().Be(new ModCell(0, 0, 0xF, 7));
        module.Patterns[0].Cells[0, ModBuilder.BpmChannel].Should().Be(new ModCell(0, 0, 0xF, 157));
        var validate = () => ModWriter.Validate(module);
        validate.Should().NotThrow();
    }

    [Fact]
    public void Build_StereoUsesVolumesOfLeftAndRightChannel()
    {
        var samples = new List<ModSample> { new("A", [0, 0]) };

        var module = ModBuilder.Build(new SongDescription("Song", samples, [0, 0, 0], 127, 7, 157, [-1, 1, 0.6]));

        var cells = module.Patterns[0].Cells;
        cells[0, ModBuilder.LeftChannel].Should().Be(new ModCell(1, 127, 0, 0)); // zcela vlevo: výchozí hlasitost 64
        cells[0, ModBuilder.RightChannel].Should().Be(default(ModCell));
        cells[1, ModBuilder.LeftChannel].Should().Be(default(ModCell));
        cells[1, ModBuilder.RightChannel].Should().Be(new ModCell(1, 127, 0, 0));
        cells[2, ModBuilder.LeftChannel].Should().Be(new ModCell(1, 127, ModBuilder.EffectSetVolume, 20));
        cells[2, ModBuilder.RightChannel].Should().Be(new ModCell(1, 127, ModBuilder.EffectSetVolume, 61));
    }

    [Fact]
    public void Build_RejectsPanCountDifferentFromSteps()
    {
        var samples = new List<ModSample> { new("A", [0, 0]) };

        var build = () => ModBuilder.Build(new SongDescription("S", samples, [0, 0], 127, 7, 157, [0]));

        build.Should().ThrowExactly<ArgumentException>();
    }

    [Fact]
    public void Build_RejectsUnknownInstrumentAndInvalidTempo()
    {
        var samples = new List<ModSample> { new("A", [0, 0]) };

        var unknownInstrument = () => ModBuilder.Build(new SongDescription("S", samples, [1], 127, 7, 157));
        var speedTooHigh = () => ModBuilder.Build(new SongDescription("S", samples, [0], 127, 32, 157));
        var bpmTooLow = () => ModBuilder.Build(new SongDescription("S", samples, [0], 127, 7, 31));
        var noSteps = () => ModBuilder.Build(new SongDescription("S", samples, [], 127, 7, 157));

        unknownInstrument.Should().ThrowExactly<ArgumentOutOfRangeException>();
        speedTooHigh.Should().ThrowExactly<ArgumentOutOfRangeException>();
        bpmTooLow.Should().ThrowExactly<ArgumentOutOfRangeException>();
        noSteps.Should().ThrowExactly<ArgumentException>();
    }
}
