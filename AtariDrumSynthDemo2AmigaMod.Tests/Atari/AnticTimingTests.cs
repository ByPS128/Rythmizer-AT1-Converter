using AtariDrumSynthDemo2AmigaMod.Atari;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Atari;

public sealed class AnticTimingTests
{
    private const int NormalWidthWithDisplayList = 0x22;

    [Fact]
    public void DmaOff_LeavesEverythingButRefresh()
    {
        var free = AnticTiming.FreeCyclesPerLine(new byte[0x10000], 0x2000, 0x00);

        free.Should().HaveCount(AnticTiming.LinesPerFrame).And.OnlyContain(cycles => cycles == 114 - 9);
    }

    /// <summary>
    ///     Display list Rythmizeru: 3 × 8 prázdných řádků, 24 řádků módu 2 (text 40 znaků) s LMS, JVB.
    ///     Ručně: obnova 312 × 9 + instrukce 3 + 24 × 3 + 3 + text 24 × (40 jmen + 8 × 40 dat znaků) = 11 526 cyklů.
    /// </summary>
    [Fact]
    public void RythmizerDisplayList_StealsHandCountedCycles()
    {
        var memory = new byte[0x10000];
        var at = 0x24F2;
        memory[at++] = 0x70;
        memory[at++] = 0x70;
        memory[at++] = 0x70;
        for (var row = 0; row < 24; row++)
        {
            var screen = 0x200B + 40 * row;
            memory[at++] = 0x42;
            memory[at++] = (byte) screen;
            memory[at++] = (byte) (screen >> 8);
        }

        memory[at++] = 0x41;
        memory[at++] = 0xF2;
        memory[at] = 0x24;

        var free = AnticTiming.FreeCyclesPerLine(memory, 0x24F2, NormalWidthWithDisplayList);

        free.Sum().Should().Be(AnticTiming.LinesPerFrame * 114 - 11526);
        free[8].Should().Be(114 - 9 - 1, "instrukce 8 prázdných řádků");
        free[32].Should().Be(114 - 9 - 3 - 40 - 40, "první řádek znaku: LMS, jména znaků a data znakové sady");
        free[33].Should().Be(114 - 9 - 40, "další řádky znaku: jen data znakové sady");
        free[32 + 192].Should().Be(114 - 9 - 3, "JVB");
        free[AnticTiming.VblankLine].Should().Be(114 - 9);
    }

    [Fact]
    public void BitmapMode_FetchesOnlyOnItsLine()
    {
        var memory = new byte[0x10000];
        memory[0x3000] = 0x4F; // mód 15 (1 řádek, 40 bajtů) s LMS
        memory[0x3003] = 0x0F;
        memory[0x3004] = 0x41;

        var free = AnticTiming.FreeCyclesPerLine(memory, 0x3000, NormalWidthWithDisplayList);

        free[8].Should().Be(114 - 9 - 3 - 40);
        free[9].Should().Be(114 - 9 - 1 - 40);
        free[10].Should().Be(114 - 9 - 3);
    }
}
