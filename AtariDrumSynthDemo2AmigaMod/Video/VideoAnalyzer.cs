using OpenCvSharp;

namespace AtariDrumSynthDemo2AmigaMod.Video;

/// <summary>Co je vidět na jednom snímku videa.</summary>
/// <param name="Index">Pořadí snímku od 0.</param>
/// <param name="StepNumber">Hodnota počítadla STEP NUMBER, nebo null, když na snímku není (titulek).</param>
/// <param name="MarkerLit">Pro každý z 10 řádků nástrojů, jestli u něj svítí značka ●.</param>
internal sealed record FrameObservation(int Index, int? StepNumber, bool[] MarkerLit);

internal sealed record VideoAnalysis(double FramesPerSecond, IReadOnlyList<FrameObservation> Frames);

/// <summary>Projde všechny snímky videa a z každého přečte značky nástrojů a počítadlo kroků.</summary>
internal static class VideoAnalyzer
{
    public static VideoAnalysis Analyze(string videoPath)
    {
        if (!File.Exists(videoPath))
        {
            throw new FileNotFoundException("Video s Atari demem neexistuje.", videoPath);
        }

        using var capture = new VideoCapture(videoPath);
        if (!capture.IsOpened())
        {
            throw new InvalidOperationException($"OpenCV video '{videoPath}' neotevřel.");
        }

        var fps = capture.Fps;
        if (fps <= 0)
        {
            throw new InvalidDataException($"Video '{videoPath}' nemá platný počet snímků za sekundu ({fps}).");
        }

        using var frame = new Mat();
        using var gray = new Mat();
        var frames = new List<FrameObservation>();
        var cell = RythmizerScreen.CellSize;
        var requiredWidth = RythmizerScreen.StepCounterX + RythmizerScreen.StepCounterDigits * cell;
        var requiredHeight = RythmizerScreen.StepCounterY + cell;

        while (capture.Read(frame) && !frame.Empty())
        {
            Cv2.CvtColor(frame, gray, ColorConversionCodes.BGR2GRAY);
            if (gray.Width < requiredWidth || gray.Height < requiredHeight)
            {
                throw new InvalidDataException($"Snímek {frames.Count} má {gray.Width}×{gray.Height} px, čekám aspoň {requiredWidth}×{requiredHeight} (záznam Rythmizeru 336×240).");
            }

            var pixels = gray.GetGenericIndexer<byte>();
            var lit = new bool[RythmizerScreen.MarkerRowCount];
            for (var row = 0; row < RythmizerScreen.MarkerRowCount; row++)
            {
                var mean = MeanOfCell(pixels, RythmizerScreen.MarkerColumnX, RythmizerScreen.FirstMarkerRowY + row * cell);
                lit[row] = mean > RythmizerScreen.MarkerLitThreshold;
            }

            var digitCells = new byte[RythmizerScreen.StepCounterDigits][];
            for (var digit = 0; digit < RythmizerScreen.StepCounterDigits; digit++)
            {
                digitCells[digit] = CopyCell(pixels, RythmizerScreen.StepCounterX + digit * cell, RythmizerScreen.StepCounterY);
            }

            frames.Add(new FrameObservation(frames.Count, StepCounterOcr.ReadNumber(digitCells), lit));
        }

        if (frames.Count == 0)
        {
            throw new InvalidDataException($"Z videa '{videoPath}' se nepodařilo přečíst žádný snímek.");
        }

        return new VideoAnalysis(fps, frames);
    }

    private static double MeanOfCell(Mat.Indexer<byte> pixels, int x, int y)
    {
        var sum = 0;
        for (var dy = 0; dy < RythmizerScreen.CellSize; dy++)
        {
            for (var dx = 0; dx < RythmizerScreen.CellSize; dx++)
            {
                sum += pixels[y + dy, x + dx];
            }
        }

        return sum / (double) (RythmizerScreen.CellSize * RythmizerScreen.CellSize);
    }

    private static byte[] CopyCell(Mat.Indexer<byte> pixels, int x, int y)
    {
        var data = new byte[RythmizerScreen.CellSize * RythmizerScreen.CellSize];
        for (var dy = 0; dy < RythmizerScreen.CellSize; dy++)
        {
            for (var dx = 0; dx < RythmizerScreen.CellSize; dx++)
            {
                data[dy * RythmizerScreen.CellSize + dx] = pixels[y + dy, x + dx];
            }
        }

        return data;
    }
}
