using AtariDrumSynthDemo2AmigaMod.Mod;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Mod;

public sealed class ModTests
{
    [Fact]
    public void ProTracker_PeriodsAndRates()
    {
        Assert.Equal(127, ProTracker.PeriodOf("A-3"));
        Assert.Equal(113, ProTracker.PeriodOf("B-3"));
        Assert.Equal(428, ProTracker.PeriodOf("C-2"));
        Assert.Throws<ArgumentException>(() => ProTracker.PeriodOf("H-3"));
        Assert.Equal(27928.31, ProTracker.SampleRateForPeriod(127), 2);
        Assert.True(ProTracker.PeriodOf("A-3") >= ProTracker.MinimumHardwarePeriod);
    }

    [Fact]
    public void ProTracker_TickUsesIntegerCiaTimer()
    {
        // 1773447 / 125 = 14187 (celočíselně) tiků CIA po 1/709379 s.
        Assert.Equal(14187 / 709379.0, ProTracker.TickSeconds(125), 12);
    }

    [Fact]
    public void ChooseTempo_FindsSpeed7Bpm157ForRythmizerStep()
    {
        var (speed, bpm, row) = ProTracker.ChooseTempo(0.1114391);

        Assert.Equal(7, speed);
        Assert.Equal(157, bpm);
        Assert.InRange(row / 0.1114391 - 1, 0, 0.0002); // +0,016 %, za 1047 kroků +18 ms
    }

    [Fact]
    public void ChooseTempo_ReturnsExactDefaultTempo()
    {
        var (speed, bpm, _) = ProTracker.ChooseTempo(6 * ProTracker.TickSeconds(125));

        Assert.Equal(6, speed);
        Assert.Equal(125, bpm);
    }

    [Fact]
    public void ChooseTempo_RejectsNonPositiveRow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ProTracker.ChooseTempo(0));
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

        Assert.Equal(1084 + 1024 + 4, bytes.Length);
        Assert.Equal("Test"u8.ToArray(), bytes[..4]);
        Assert.All(bytes[4..20], value => Assert.Equal(0, value));

        // Hlavička vzorku 1: jméno, délka 2 slova, jemné ladění −1 = 0x0F, hlasitost 64, smyčka 0 / 1 slovo.
        Assert.Equal("KICK"u8.ToArray(), bytes[20..24]);
        Assert.Equal(new byte[] { 0, 2, 0x0F, 64, 0, 0, 0, 1 }, bytes[42..50]);

        // Prázdný vzorek 2: nulová délka a hlasitost, délka smyčky 1 slovo.
        Assert.Equal(new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 }, bytes[72..80]);

        Assert.Equal(1, bytes[950]);
        Assert.Equal(127, bytes[951]);
        Assert.Equal(0, bytes[952]);
        Assert.Equal("M.K."u8.ToArray(), bytes[1080..1084]);

        // Řádek 0: kanál 1 nota (vzorek 1, perioda 127), kanál 2 efekt F07; řádek 63 kanál 4 efekt F9D.
        Assert.Equal(new byte[] { 0x00, 127, 0x10, 0x00 }, bytes[1084..1088]);
        Assert.Equal(new byte[] { 0x00, 0x00, 0x0F, 0x07 }, bytes[1088..1092]);
        Assert.Equal(new byte[] { 0x00, 0x00, 0x0F, 157 }, bytes[(1084 + 63 * 16 + 12)..(1084 + 64 * 16)]);

        Assert.Equal(new byte[] { 0, 0, 10, 0xF6 }, bytes[^4..]);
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
        Assert.Equal(new byte[] { 0x10 | 0x03, 0x58, 0x30 | 0x0C, 0x40 }, bytes[cell..(cell + 4)]);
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

        Assert.Throws<InvalidOperationException>(() => ModWriter.Validate(module));
    }

    [Fact]
    public void Build_MonoPutsEveryHitToCenterOfBothChannels()
    {
        var samples = new List<ModSample> { new("A", [0, 0]), new("B", [0, 0]) };
        var steps = Enumerable.Range(0, 65).Select(step => step switch { 0 => 0, 2 => (int?) 1, 64 => 1, _ => null }).ToList();

        var module = ModBuilder.Build(new SongDescription("Song", samples, steps, 127, 7, 157));

        var center = new ModCell(1, 127, ModBuilder.EffectSetVolume, 45);
        Assert.Equal(2, module.Patterns.Count);
        Assert.Equal([0, 1], module.Orders);
        Assert.Equal(center, module.Patterns[0].Cells[0, ModBuilder.LeftChannel]);
        Assert.Equal(center, module.Patterns[0].Cells[0, ModBuilder.RightChannel]);
        Assert.Equal(default, module.Patterns[0].Cells[1, ModBuilder.LeftChannel]);
        Assert.Equal(default, module.Patterns[0].Cells[1, ModBuilder.RightChannel]);
        Assert.Equal(center with { Sample = 2 }, module.Patterns[0].Cells[2, ModBuilder.LeftChannel]);
        Assert.Equal(center with { Sample = 2 }, module.Patterns[1].Cells[0, ModBuilder.RightChannel]);
        Assert.Equal(new ModCell(0, 0, 0xF, 7), module.Patterns[0].Cells[0, ModBuilder.SpeedChannel]);
        Assert.Equal(new ModCell(0, 0, 0xF, 157), module.Patterns[0].Cells[0, ModBuilder.BpmChannel]);
        ModWriter.Validate(module);
    }

    [Fact]
    public void Build_StereoUsesVolumesOfLeftAndRightChannel()
    {
        var samples = new List<ModSample> { new("A", [0, 0]) };

        var module = ModBuilder.Build(new SongDescription("Song", samples, [0, 0, 0], 127, 7, 157, [-1, 1, 0.6]));

        var cells = module.Patterns[0].Cells;
        Assert.Equal(new ModCell(1, 127, 0, 0), cells[0, ModBuilder.LeftChannel]); // zcela vlevo: výchozí hlasitost 64
        Assert.Equal(default, cells[0, ModBuilder.RightChannel]);
        Assert.Equal(default, cells[1, ModBuilder.LeftChannel]);
        Assert.Equal(new ModCell(1, 127, 0, 0), cells[1, ModBuilder.RightChannel]);
        Assert.Equal(new ModCell(1, 127, ModBuilder.EffectSetVolume, 20), cells[2, ModBuilder.LeftChannel]);
        Assert.Equal(new ModCell(1, 127, ModBuilder.EffectSetVolume, 61), cells[2, ModBuilder.RightChannel]);
    }

    [Fact]
    public void Build_RejectsPanCountDifferentFromSteps()
    {
        var samples = new List<ModSample> { new("A", [0, 0]) };
        Assert.Throws<ArgumentException>(() => ModBuilder.Build(new SongDescription("S", samples, [0, 0], 127, 7, 157, [0])));
    }

    [Fact]
    public void Build_RejectsUnknownInstrumentAndInvalidTempo()
    {
        var samples = new List<ModSample> { new("A", [0, 0]) };
        Assert.Throws<ArgumentOutOfRangeException>(() => ModBuilder.Build(new SongDescription("S", samples, [1], 127, 7, 157)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ModBuilder.Build(new SongDescription("S", samples, [0], 127, 32, 157)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ModBuilder.Build(new SongDescription("S", samples, [0], 127, 7, 31)));
        Assert.Throws<ArgumentException>(() => ModBuilder.Build(new SongDescription("S", samples, [], 127, 7, 157)));
    }
}
