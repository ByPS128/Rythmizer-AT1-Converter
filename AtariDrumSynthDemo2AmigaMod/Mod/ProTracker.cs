namespace AtariDrumSynthDemo2AmigaMod.Mod;

/// <summary>Konstanty a výpočty ProTrackeru pro Amigu PAL.</summary>
internal static class ProTracker
{
    /// <summary>Hodiny Pauly na PAL Amize (7 093 789,2 Hz / 2): frekvence přehrávání vzorku = PaulaClock / perioda.</summary>
    public const double PaulaClockPal = 3546895.0;

    /// <summary>Hodiny CIA na PAL Amize; časovač tempa v ProTrackeru = CiaTempoConstant / BPM tiků CIA.</summary>
    public const double CiaClockPal = 709379.0;

    public const int CiaTempoConstant = 1773447;

    /// <summary>
    ///     Nejmenší perioda, kterou Paula přehraje přes DMA spolehlivě (Amiga Hardware Reference Manual). Nota A-3
    ///     (127) je nejvyšší nota ProTrackeru nad touto hranicí.
    /// </summary>
    public const int MinimumHardwarePeriod = 124;

    public const int RowsPerPattern = 64;

    public const int Channels = 4;

    public const int MaxSamples = 31;

    /// <summary>Formát M.K. dovoluje 64 patternů (víc má značku M!K!).</summary>
    public const int MaxPatterns = 64;

    public const int MaxOrders = 128;

    public const int MaxSampleBytes = 65535 * 2;

    public const int EffectSetSpeed = 0xF;

    /// <summary>Periody bez jemného ladění, C-1 až B-3.</summary>
    private static readonly Dictionary<string, int> NotePeriods = new()
    {
        ["C-1"] = 856, ["C#1"] = 808, ["D-1"] = 762, ["D#1"] = 720, ["E-1"] = 678, ["F-1"] = 640,
        ["F#1"] = 604, ["G-1"] = 570, ["G#1"] = 538, ["A-1"] = 508, ["A#1"] = 480, ["B-1"] = 453,
        ["C-2"] = 428, ["C#2"] = 404, ["D-2"] = 381, ["D#2"] = 360, ["E-2"] = 339, ["F-2"] = 320,
        ["F#2"] = 302, ["G-2"] = 285, ["G#2"] = 269, ["A-2"] = 254, ["A#2"] = 240, ["B-2"] = 226,
        ["C-3"] = 214, ["C#3"] = 202, ["D-3"] = 190, ["D#3"] = 180, ["E-3"] = 170, ["F-3"] = 160,
        ["F#3"] = 151, ["G-3"] = 143, ["G#3"] = 135, ["A-3"] = 127, ["A#3"] = 120, ["B-3"] = 113
    };

    public static int PeriodOf(string note) =>
        NotePeriods.TryGetValue(note, out var period) ? period : throw new ArgumentException($"Neznámá nota '{note}'.", nameof(note));

    /// <summary>Vzorkovací frekvence, při které vzorek zahraný danou periodou zní v původní výšce.</summary>
    public static double SampleRateForPeriod(int period) => PaulaClockPal / period;

    /// <summary>Délka tiku v sekundách při daném BPM (časování CIA, jak ho počítá ProTracker).</summary>
    public static double TickSeconds(int bpm) => (CiaTempoConstant / bpm) / CiaClockPal;

    /// <summary>
    ///     Najde rychlost (tiky na řádek, 1–31) a BPM (32–255), jejichž délka řádku je nejblíž požadované. Při shodě
    ///     vyhraje menší rychlost.
    /// </summary>
    public static (int Speed, int Bpm, double RowSeconds) ChooseTempo(double rowSeconds)
    {
        if (rowSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rowSeconds), "Délka řádku musí být kladná.");
        }

        var best = (Speed: 6, Bpm: 125, RowSeconds: 6 * TickSeconds(125));
        var bestError = double.MaxValue;
        for (var speed = 1; speed <= 31; speed++)
        {
            for (var bpm = 32; bpm <= 255; bpm++)
            {
                var row = speed * TickSeconds(bpm);
                var error = Math.Abs(row - rowSeconds);
                if (error < bestError - 1e-15)
                {
                    bestError = error;
                    best = (speed, bpm, row);
                }
            }
        }

        return best;
    }
}
