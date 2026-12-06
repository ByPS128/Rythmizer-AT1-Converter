using AtariDrumSynthDemo2AmigaMod.Audio;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Audio;

/// <summary>Syntetické signály, které napodobují výstup POKEY a jeho záznam přes horní propust.</summary>
internal static class SignalTestData
{
    public const int Rate = 44100;

    /// <summary>Unipolární obdélník (0 / úroveň) dané frekvence a délky, jako zvuk POKEY.</summary>
    public static void AddPulses(double[] target, double startSeconds, double lengthSeconds, double frequency, double level)
    {
        var start = (int) (startSeconds * Rate);
        var length = (int) (lengthSeconds * Rate);
        for (var i = 0; i < length && start + i < target.Length; i++)
        {
            var phase = i * frequency / Rate % 1.0;
            target[start + i] = phase < 0.5 ? level : 0;
        }
    }

    /// <summary>Výstup POKEY s údery v daných časech, prohnaný horní propustí záznamu.</summary>
    public static (double[] Pokey, double[] Recorded) Record(double seconds, IEnumerable<(double Time, double Length, double Frequency, double Level)> hits)
    {
        var pokey = new double[(int) (seconds * Rate)];
        foreach (var hit in hits)
        {
            AddPulses(pokey, hit.Time, hit.Length, hit.Frequency, hit.Level);
        }

        var recorded = HighPassFilter.Apply(pokey, HighPassFilter.Alpha(HighPassFilter.DefaultTimeConstantSeconds, Rate));
        return (pokey, recorded);
    }
}
