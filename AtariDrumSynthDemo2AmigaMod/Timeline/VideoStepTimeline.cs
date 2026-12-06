using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Timeline;

/// <summary>Jeden krok sekvenceru tak, jak ho ukazuje video.</summary>
/// <param name="Number">Číslo kroku z počítadla STEP NUMBER.</param>
/// <param name="StartFrame">První snímek kroku.</param>
/// <param name="FrameCount">Počet snímků kroku.</param>
/// <param name="MarkerRow">
///     Řádek (0–9), u kterého se během kroku nově rozsvítila značka, nebo null. Značka, která v prvním snímku kroku
///     jen dosvítila z předchozího kroku, se nepočítá.
/// </param>
internal sealed record VideoStep(int Number, int StartFrame, int FrameCount, int? MarkerRow);

/// <param name="FramesPerStep">Délka kroku ve snímcích videa podle lineárního proložení začátků kroků.</param>
/// <param name="FirstStepFrame">Proložený začátek kroku 0 ve snímcích (desetinné číslo).</param>
/// <param name="MaxFitResidualFrames">Největší odchylka začátku kroku od proložení (zaokrouhlení na snímek ≈ 0,5).</param>
internal sealed record VideoTimeline(
    IReadOnlyList<VideoStep> Steps,
    double FramesPerStep,
    double FirstStepFrame,
    double MaxFitResidualFrames,
    IReadOnlyList<string> Warnings);

/// <summary>
///     Z pozorování snímků sestaví kroky sekvenceru. Krok k ≥ 1 začíná snímkem, kdy počítadlo poprvé ukáže k.
///     Krok 0 začíná prvním snímkem se svítící značkou, kdy počítadlo ukazuje 0 (počítadlo ukazuje 0 už v režimu
///     RECORD, kdy nic nehraje).
/// </summary>
internal static class VideoStepTimeline
{
    public static VideoTimeline Build(IReadOnlyList<FrameObservation> frames)
    {
        var warnings = new List<string>();
        var starts = new SortedDictionary<int, int>();
        int? lastNumber = null;
        foreach (var frame in frames)
        {
            if (frame.StepNumber is not { } number)
            {
                continue;
            }

            if (lastNumber is { } previous && number != previous)
            {
                if (number != previous + 1)
                {
                    warnings.Add($"Počítadlo skočilo z {previous} na {number} ve snímku {frame.Index}; chybějící začátky kroků dopočítám.");
                }

                if (number > previous && !starts.ContainsKey(number))
                {
                    starts[number] = frame.Index;
                }
            }

            lastNumber = number;
        }

        if (starts.Count < 2)
        {
            throw new InvalidDataException("Ve videu nejsou aspoň dvě změny počítadla STEP NUMBER, nelze určit kroky.");
        }

        var (framesPerStep, firstStepFrame, maxResidual) = FitStarts(starts);
        var lastStep = starts.Keys.Max();
        for (var step = starts.Keys.Min(); step <= lastStep; step++)
        {
            if (!starts.ContainsKey(step))
            {
                starts[step] = (int) Math.Round(firstStepFrame + framesPerStep * step);
            }
        }

        var firstCounterStep = starts.Keys.Min();
        if (firstCounterStep == 1)
        {
            starts[0] = FindStepZeroStart(frames, starts[1], framesPerStep);
        }

        var stepList = new List<VideoStep>();
        var numbers = starts.Keys.ToList();
        for (var i = 0; i < numbers.Count; i++)
        {
            var start = starts[numbers[i]];
            var end = i + 1 < numbers.Count ? starts[numbers[i + 1]] : Math.Min(frames.Count, start + (int) Math.Round(framesPerStep));
            var markerRow = FindMarkerRow(frames, start, end, numbers[i], warnings);
            stepList.Add(new VideoStep(numbers[i], start, end - start, markerRow));
        }

        return new VideoTimeline(stepList, framesPerStep, firstStepFrame, maxResidual, warnings);
    }

    private static int FindStepZeroStart(IReadOnlyList<FrameObservation> frames, int stepOneStart, double framesPerStep)
    {
        // Hledám svítící značku nejvýš dva kroky před krokem 1 (dál už je režim RECORD bez přehrávání).
        var earliest = Math.Max(0, stepOneStart - (int) Math.Ceiling(2 * framesPerStep));
        for (var index = earliest; index < stepOneStart; index++)
        {
            if (frames[index].StepNumber == 0 && frames[index].MarkerLit.Any(lit => lit))
            {
                return index;
            }
        }

        return Math.Max(0, stepOneStart - (int) Math.Round(framesPerStep));
    }

    private static int? FindMarkerRow(IReadOnlyList<FrameObservation> frames, int start, int end, int stepNumber, List<string> warnings)
    {
        var newlyLit = new List<(int Row, int Frame)>();
        for (var index = start; index < end; index++)
        {
            var current = frames[index].MarkerLit;
            for (var row = 0; row < current.Length; row++)
            {
                if (!current[row])
                {
                    continue;
                }

                // V prvním snímku kroku může ještě svítit značka předchozího kroku; ta se nepočítá.
                var carriedOver = index == start && index > 0 && frames[index - 1].MarkerLit[row];
                if (!carriedOver && newlyLit.All(item => item.Row != row))
                {
                    newlyLit.Add((row, index));
                }
            }
        }

        if (newlyLit.Count == 0)
        {
            return null;
        }

        if (newlyLit.Count > 1)
        {
            var names = string.Join(", ", newlyLit.Select(item => RythmizerScreen.RowNames[item.Row]));
            warnings.Add($"V kroku {stepNumber} se rozsvítilo víc značek ({names}); beru poslední.");
        }

        return newlyLit.MaxBy(item => item.Frame).Row;
    }

    private static (double Slope, double Intercept, double MaxResidual) FitStarts(SortedDictionary<int, int> starts)
    {
        var x = starts.Keys.Select(k => (double) k).ToArray();
        var y = starts.Values.Select(v => (double) v).ToArray();
        var (slope, intercept) = LinearFit.Fit(x, y);
        var maxResidual = x.Select((xi, i) => Math.Abs(y[i] - (intercept + slope * xi))).Max();
        return (slope, intercept, maxResidual);
    }
}
