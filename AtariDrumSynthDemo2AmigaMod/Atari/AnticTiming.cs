namespace AtariDrumSynthDemo2AmigaMod.Atari;

/// <summary>
///     Kolik cyklů CPU zbývá na každém řádku PAL snímku, když si ANTIC bere sběrnici pro obraz. Model pro textové
///     a grafické módy bez hrubého/jemného posunu a bez P/M grafiky (Rythmizer: SDMCTL $22, mód 2):
///     <list type="bullet">
///         <item>obnova paměti: 9 cyklů na každém řádku;</item>
///         <item>instrukce display listu: 1 cyklus, LMS a skok +2;</item>
///         <item>textový mód: na prvním řádku znaku jména znaků (šířka B bajtů) + data znakové sady (B), na dalších
///         řádcích jen data znakové sady (B); grafický mód: B bajtů na prvním řádku;</item>
///         <item>obraz začíná na řádku 8, JVB čeká na vertikální zatemnění (řádek 248).</item>
///     </list>
///     Malé odchylky modelu od skutečného ANTICu pohltí kalibrovaná spotřeba obsluhy VBI (AtariMachine).
/// </summary>
internal static class AnticTiming
{
    public const int CyclesPerLine = 114;
    public const int LinesPerFrame = 312;
    public const int FirstDisplayLine = 8;
    public const int VblankLine = 248;
    public const int RefreshCycles = 9;

    /// <summary>Volné cykly CPU na řádcích 0–311.</summary>
    public static int[] FreeCyclesPerLine(byte[] memory, int displayList, int dmaControl)
    {
        var stolen = new int[LinesPerFrame];
        for (var line = 0; line < LinesPerFrame; line++)
        {
            stolen[line] = RefreshCycles;
        }

        if ((dmaControl & 0x20) == 0)
        {
            return ToFree(stolen);
        }

        var width = (dmaControl & 0x03) switch
        {
            1 => 32,
            2 => 40,
            3 => 48,
            _ => 0
        };
        var line0 = FirstDisplayLine;
        var address = displayList;
        var guard = 0;
        while (line0 < VblankLine && guard++ < 512)
        {
            var instruction = memory[address & 0xFFFF];
            var mode = instruction & 0x0F;
            stolen[line0] += 1;
            if (mode == 0)
            {
                line0 += ((instruction >> 4) & 7) + 1;
                address++;
                continue;
            }

            if (mode == 1)
            {
                stolen[line0] += 2;
                if ((instruction & 0x40) != 0)
                {
                    break; // JVB: zbytek do zatemnění bez obrazu
                }

                address = BytePattern.Word(memory, address + 1);
                line0++;
                continue;
            }

            if ((instruction & 0x40) != 0)
            {
                stolen[line0] += 2;
                address += 3;
            }
            else
            {
                address++;
            }

            var (lines, bytesPerLine, characterMode) = Mode(mode, width);
            for (var row = 0; row < lines && line0 + row < LinesPerFrame; row++)
            {
                if (row == 0)
                {
                    stolen[line0] += bytesPerLine;
                }

                if (characterMode)
                {
                    stolen[line0 + row] += bytesPerLine;
                }
            }

            line0 += lines;
        }

        return ToFree(stolen);
    }

    /// <summary>Řádky na řádek módu, bajty na řádek (při šířce 40) a jestli jde o textový mód.</summary>
    private static (int Lines, int Bytes, bool Character) Mode(int mode, int width) => mode switch
    {
        2 => (8, width, true),
        3 => (10, width, true),
        4 => (8, width, true),
        5 => (16, width, true),
        6 => (8, width / 2, true),
        7 => (16, width / 2, true),
        8 => (8, width / 4, false),
        9 => (4, width / 4, false),
        10 => (4, width / 2, false),
        11 => (2, width / 2, false),
        12 => (1, width / 2, false),
        13 => (2, width, false),
        14 => (1, width, false),
        15 => (1, width, false),
        _ => throw new InvalidDataException($"Neznámý mód ANTIC {mode}.")
    };

    private static int[] ToFree(int[] stolen) => stolen.Select(value => Math.Max(1, CyclesPerLine - value)).ToArray();
}
