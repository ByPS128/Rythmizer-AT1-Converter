namespace AtariDrumSynthDemo2AmigaMod.Audio;

/// <summary>Hledá začátky zvuků, které začínají po tichu (z nich se přesně měří mřížka kroků).</summary>
internal static class OnsetDetector
{
    /// <summary>Minimální délka ticha před začátkem zvuku (5 ms při 44,1 kHz).</summary>
    public const double MinimumSilenceSeconds = 0.005;

    /// <summary>Indexy vzorků, kde po aspoň 5 ms ticha přijde první hrana zvuku.</summary>
    public static List<int> FindCleanOnsets(SignalEnvelope envelope, int sampleRate, int fromIndex = 0)
    {
        var onsets = new List<int>();
        var minimumSilence = (int) Math.Round(MinimumSilenceSeconds * sampleRate);
        var silent = envelope.Silent;
        var index = Math.Max(1, fromIndex);
        while (index < silent.Length)
        {
            if (!silent[index])
            {
                index++;
                continue;
            }

            var runStart = index;
            while (index < silent.Length && silent[index])
            {
                index++;
            }

            if (index >= silent.Length || index - runStart < minimumSilence)
            {
                continue;
            }

            var edge = FindEdge(envelope, index - 30, index + 120);
            if (edge is { } found)
            {
                onsets.Add(found);
            }
        }

        return onsets;
    }

    /// <summary>První vzorek v rozsahu, kde skok signálu překročí práh hrany.</summary>
    public static int? FindEdge(SignalEnvelope envelope, int from, int to)
    {
        var difference = envelope.Difference;
        var threshold = envelope.EdgeThreshold;
        for (var i = Math.Max(1, from); i < Math.Min(to, difference.Length); i++)
        {
            if (Math.Abs(difference[i]) > threshold)
            {
                return i;
            }
        }

        return null;
    }
}
