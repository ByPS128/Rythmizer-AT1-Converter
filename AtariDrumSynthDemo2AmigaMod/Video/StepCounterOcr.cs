namespace AtariDrumSynthDemo2AmigaMod.Video;

/// <summary>
///     Čte počítadlo STEP NUMBER porovnáním buněk 8×8 px s číslicemi písma Atari.
/// </summary>
internal static class StepCounterOcr
{
    /// <summary>
    ///     Rozpozná jednu číslici z 64 hodnot jasu (po řádcích). Vrací -1, když buňka neodpovídá žádné číslici
    ///     (například titulní obrazovka bez počítadla).
    /// </summary>
    public static int RecognizeDigit(ReadOnlySpan<byte> cellPixels)
    {
        if (cellPixels.Length != RythmizerScreen.CellSize * RythmizerScreen.CellSize)
        {
            throw new ArgumentException($"Buňka musí mít {RythmizerScreen.CellSize * RythmizerScreen.CellSize} pixelů.", nameof(cellPixels));
        }

        var bestDigit = -1;
        var bestMismatch = int.MaxValue;
        for (var digit = 0; digit < RythmizerScreen.DigitGlyphs.Length; digit++)
        {
            var mismatch = CountMismatch(cellPixels, RythmizerScreen.DigitGlyphs[digit]);
            if (mismatch < bestMismatch)
            {
                bestMismatch = mismatch;
                bestDigit = digit;
            }
        }

        return bestMismatch <= RythmizerScreen.MaxGlyphMismatch ? bestDigit : -1;
    }

    /// <summary>
    ///     Složí číslo z buněk číslic (zleva doprava). Vrací null, když některá buňka není číslice.
    /// </summary>
    public static int? ReadNumber(IReadOnlyList<byte[]> digitCells)
    {
        var value = 0;
        foreach (var cell in digitCells)
        {
            var digit = RecognizeDigit(cell);
            if (digit < 0)
            {
                return null;
            }

            value = value * 10 + digit;
        }

        return value;
    }

    private static int CountMismatch(ReadOnlySpan<byte> cellPixels, byte[] glyph)
    {
        var mismatch = 0;
        for (var row = 0; row < RythmizerScreen.CellSize; row++)
        {
            for (var column = 0; column < RythmizerScreen.CellSize; column++)
            {
                var glyphBitSet = (glyph[row] & (0x80 >> column)) != 0;
                var pixelBright = cellPixels[row * RythmizerScreen.CellSize + column] > RythmizerScreen.GlyphBrightThreshold;

                // Inverzní písmo: bit písma = tmavý pixel, prázdný bit = světlé pozadí.
                if (glyphBitSet == pixelBright)
                {
                    mismatch++;
                }
            }
        }

        return mismatch;
    }
}
