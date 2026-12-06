using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Mod;

/// <summary>Proč má úder danou polohu ve stereu.</summary>
internal enum PanRole
{
    /// <summary>Mimo salvu: poloha podle nástroje (StereoRules.Positions), výchozí uprostřed.</summary>
    Groove,

    /// <summary>Salva: údery střídavě vlevo a vpravo, strana prvního úderu podle pravidel.</summary>
    Salvo
}

/// <summary>Poloha úderu: −1 = zcela vlevo, 0 = uprostřed, +1 = zcela vpravo.</summary>
internal readonly record struct StepPan(double Position, PanRole Role);

/// <summary>
///     Stereo rozmístění úderů dema (Atari hrálo mono, Amiga MOD má levé a pravé kanály) podle pravidel
///     <see cref="StereoRules" />; platná definice a důvody jsou v Program.cs.
/// </summary>
internal static class StereoPlanner
{
    /// <summary>Poloha pro každý krok (null pro ticho). Vstup jsou indexy nástrojů Rythmizeru (0–8).</summary>
    public static IReadOnlyList<StepPan?> Plan(IReadOnlyList<int?> instruments, StereoRules rules)
    {
        rules.Validate();
        if (instruments.Any(instrument => instrument is < 0 or >= RythmizerScreen.InstrumentCount))
        {
            throw new ArgumentOutOfRangeException(nameof(instruments), "Index nástroje musí být 0–8.");
        }

        var plan = instruments
            .Select(instrument => instrument is { } index ? new StepPan(rules.Positions.GetValueOrDefault((RythmizerInstrument) index), PanRole.Groove) : (StepPan?) null)
            .ToArray();
        var salvoStartsLeft = rules.FirstSalvoStartsLeft;
        var step = 0;
        while (step < instruments.Count)
        {
            var end = step;
            while (end < instruments.Count && instruments[end] is { } instrument && rules.SalvoInstruments.Contains((RythmizerInstrument) instrument))
            {
                end++;
            }

            if (end - step >= rules.MinimumSalvoLength)
            {
                // Lichý úder salvy (i = 0, 2, …) na stranu, kterou salva začíná, sudý na druhou.
                var first = (salvoStartsLeft ? -1.0 : 1.0) * rules.SalvoWidth;
                for (var i = 0; i < end - step; i++)
                {
                    plan[step + i] = new StepPan(i % 2 == 0 ? first : -first, PanRole.Salvo);
                }

                if (rules.NextSalvoStartsOpposite)
                {
                    salvoStartsLeft = !salvoStartsLeft;
                }
            }

            step = Math.Max(end, step + 1);
        }

        return plan;
    }

    /// <summary>
    ///     Hlasitost levého a pravého kanálu podle polohy se zachováním výkonu: krajní poloha 64 + 0,
    ///     střed 45 + 45 (64/√2), takže úder mimo střed nezní hlasitěji ani tišeji než uprostřed.
    /// </summary>
    public static (int Left, int Right) Volumes(double position)
    {
        var clamped = Math.Clamp(position, -1, 1);
        var angle = (clamped + 1) / 2 * Math.PI / 2;
        return ((int) Math.Round(64 * Math.Cos(angle)), (int) Math.Round(64 * Math.Sin(angle)));
    }
}
