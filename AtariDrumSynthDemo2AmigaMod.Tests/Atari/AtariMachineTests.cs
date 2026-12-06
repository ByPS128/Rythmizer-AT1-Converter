using AtariDrumSynthDemo2AmigaMod.Atari;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Atari;

public sealed class AtariMachineTests
{
    private const int FrameCycles = AnticTiming.LinesPerFrame * AnticTiming.CyclesPerLine;
    private const byte Nop = 0xEA;

    /// <summary>Stroj se 100 volnými cykly na každém řádku a programem od $2000.</summary>
    private static AtariMachine Machine(int vbiCycles, params byte[] program)
    {
        var memory = new byte[0x10000];
        program.CopyTo(memory, 0x2000);
        var free = Enumerable.Repeat(100, AnticTiming.LinesPerFrame).ToArray();
        var machine = new AtariMachine(memory, free, vbiCycles, 44100);
        machine.Cpu.PC = 0x2000;
        return machine;
    }

    /// <summary>Smyčka samých NOP přes celou stránku a JMP zpět.</summary>
    private static byte[] NopLoop() => [.. Enumerable.Repeat(Nop, 200), 0x4C, 0x00, 0x20];

    private static int StepsUntil(AtariMachine machine, long cycle)
    {
        var steps = 0;
        while (machine.CurrentCycle < cycle)
        {
            machine.Step();
            steps++;
        }

        return steps;
    }

    [Fact]
    public void Time_AdvancesByWholeLinesWhateverTheCpuGets()
    {
        var machine = Machine(0, Enumerable.Repeat(Nop, 60).ToArray());

        for (var i = 0; i < 50; i++)
        {
            machine.Step();
        }

        // 50 × NOP = 100 cyklů = všechny volné cykly řádku 0, čas je na konci řádku.
        machine.CurrentCycle.Should().Be(AnticTiming.CyclesPerLine);
    }

    [Fact]
    public void Vbi_TakesItsCyclesFromTheCpuOncePerFrame()
    {
        var withoutVbi = Machine(0, NopLoop());
        var withVbi = Machine(1000, NopLoop());

        var plain = StepsUntil(withoutVbi, FrameCycles);
        var loaded = StepsUntil(withVbi, FrameCycles);

        // Smyčka: 200 × NOP (2 cykly) + JMP (3) = 201 instrukcí za 403 cyklů.
        // Snímek: 312 × 100 volných cyklů = 15 561 instrukcí, VBI ubere 1000 cyklů = 499 instrukcí.
        plain.Should().BeCloseTo(312 * 100 * 201 / 403, 2);
        (plain - loaded).Should().BeCloseTo(1000 * 201 / 403, 2);
    }

    [Fact]
    public void CallIntoRom_ReturnsImmediately()
    {
        // JSR SIOINV ($E465) jako na začátku Rythmizeru, pak NOP.
        var machine = Machine(0, 0x20, 0x65, 0xE4, Nop);

        machine.Step();
        machine.Cpu.PC.Should().Be(0xE465);
        machine.Step();

        machine.Cpu.PC.Should().Be(0x2003);
        machine.Cpu.S.Should().Be(0xFF);
    }

    [Fact]
    public void PokeyRegisters_AreMirroredEvery16Bytes()
    {
        // STA $D211 (= AUDC1) s A = $1F (volume only, hlasitost 15), pak NOP smyčka.
        var machine = Machine(0, [0xA9, 0x1F, 0x8D, 0x11, 0xD2, .. NopLoop()]);
        StepsUntil(machine, (long) (0.05 * Pokey.ClockHz));

        machine.FlushAudio();
        var output = machine.Pokey.Output(machine.Pokey.AvailableSamples - 100);

        output.Skip(100).Should().OnlyContain(value => Math.Abs(value - 0.25f) < 1e-5);
    }

    [Fact]
    public void IoAndRom_AreNotRam()
    {
        var machine = Machine(0);

        machine.Write(0xC000, 0x12);
        machine.Write(0xD40E, 0x40);

        machine.Memory[0xC000].Should().Be(0);
        machine.Read(0xD40E).Should().Be(0xFF);
        machine.Read(0xD000).Should().Be(0xFF);
    }

    [Fact]
    public void Constructor_RejectsWrongSizes()
    {
        var create = () => new AtariMachine(new byte[100], new int[AnticTiming.LinesPerFrame], 0, 44100);

        create.Should().Throw<ArgumentException>();
    }
}
