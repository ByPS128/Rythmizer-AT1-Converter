using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Video;

public sealed class StepCounterOcrTests
{
    /// <summary>Vykreslí číslici tak, jak ji ukazuje počítadlo: inverzně (bit písma = tmavý pixel).</summary>
    internal static byte[] RenderDigit(int digit, params int[] flippedPixels)
    {
        var cell = new byte[64];
        var glyph = RythmizerScreen.DigitGlyphs[digit];
        for (var row = 0; row < 8; row++)
        {
            for (var column = 0; column < 8; column++)
            {
                var bitSet = (glyph[row] & (0x80 >> column)) != 0;
                cell[row * 8 + column] = bitSet ? (byte) 0 : (byte) 200;
            }
        }

        foreach (var pixel in flippedPixels)
        {
            cell[pixel] = cell[pixel] == 0 ? (byte) 200 : (byte) 0;
        }

        return cell;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void RecognizeDigit_ReadsEveryRomGlyph(int digit)
    {
        Assert.Equal(digit, StepCounterOcr.RecognizeDigit(RenderDigit(digit)));
    }

    [Fact]
    public void RecognizeDigit_ToleratesTwoCompressionErrors()
    {
        Assert.Equal(8, StepCounterOcr.RecognizeDigit(RenderDigit(8, 0, 63)));
    }

    [Fact]
    public void RecognizeDigit_RejectsBlankCell()
    {
        // Titulní obrazovka: v místě počítadla je tma, žádná číslice.
        Assert.Equal(-1, StepCounterOcr.RecognizeDigit(new byte[64]));
    }

    [Fact]
    public void RecognizeDigit_RejectsCellFarFromAnyDigit()
    {
        var noisy = RenderDigit(1, 0, 1, 2, 3, 4, 5, 6, 7, 56, 57, 58, 59);
        Assert.Equal(-1, StepCounterOcr.RecognizeDigit(noisy));
    }

    [Fact]
    public void RecognizeDigit_ThrowsOnWrongCellSize()
    {
        Assert.Throws<ArgumentException>(() => StepCounterOcr.RecognizeDigit(new byte[63]));
    }

    [Fact]
    public void ReadNumber_ComposesDigitsLeftToRight()
    {
        var cells = new[] { RenderDigit(0), RenderDigit(1), RenderDigit(0), RenderDigit(4), RenderDigit(7) };
        Assert.Equal(1047, StepCounterOcr.ReadNumber(cells));
    }

    [Fact]
    public void ReadNumber_ReturnsNullWhenAnyCellIsNotDigit()
    {
        var cells = new[] { RenderDigit(0), new byte[64], RenderDigit(0), RenderDigit(0), RenderDigit(1) };
        Assert.Null(StepCounterOcr.ReadNumber(cells));
    }
}
