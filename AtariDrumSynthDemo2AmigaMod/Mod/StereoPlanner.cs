using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Mod;

/// <summary>Proč má úder danou polohu ve stereu.</summary>
internal enum PanRole
{
    /// <summary>Rytmický základ: uprostřed.</summary>
    Groove,

    /// <summary>Salva v přechodu: přejezd přes celou šířku, směr se střídá od salvy k salvě.</summary>
    Salvo,

    /// <summary>Přechod bez salvy: údery střídavě vlevo a vpravo.</summary>
    Alternate,

    /// <summary>Osamocený tom mimo přechod: pevné místo jako na bicí soupravě.</summary>
    KitTom
}

/// <summary>Poloha úderu: −1 = zcela vlevo, 0 = uprostřed, +1 = zcela vpravo.</summary>
internal readonly record struct StepPan(double Position, PanRole Role);

/// <summary>
///     Stereo rozmístění úderů dema (Atari hrálo mono, Amiga MOD má levé a pravé kanály). Pravidla dohodnutá
///     s Petrem 6. 12. 2026:
///     <list type="number">
///         <item>Přechod = aspoň 3 kroky za sebou jen ze SNARE, TOM 1–3 a CLAPS (bez pauzy a jiného nástroje).</item>
///         <item>Salva = v přechodu aspoň 4× stejný úder za sebou: přejezd přes celou šířku; první salva zprava doleva,
///         další zleva doprava a tak dál střídavě přes celou píseň.</item>
///         <item>Údery přechodu mimo salvu: střídavě vlevo a vpravo, první na opačnou stranu, než skončil předchozí
///         úder přechodu (úplně první doleva).</item>
///         <item>Tomy mimo přechod: TOM 1 vlevo, TOM 2 uprostřed, TOM 3 vpravo (poloha ±0,6 jako na soupravě).</item>
///         <item>Všechno ostatní (HH, BASS DRUM, WOOD BLOCK, SNARE a CLAPS v rytmu) uprostřed.</item>
///     </list>
/// </summary>
internal static class StereoPlanner
{
    public const int MinimumFillLength = 3;
    public const int MinimumSalvoLength = 4;

    /// <summary>Poloha tomů mimo přechod; ne krajní, ať zní přirozeně jako souprava v prostoru.</summary>
    public const double KitTomPan = 0.6;

    private const int Snare = 2;
    private const int Tom1 = 4;
    private const int Tom2 = 5;
    private const int Tom3 = 6;
    private const int Claps = 8;

    private static readonly HashSet<int> FillInstruments = [Snare, Tom1, Tom2, Tom3, Claps];

    /// <summary>Poloha pro každý krok (null pro ticho). Vstup jsou indexy nástrojů Rythmizeru (0–8).</summary>
    public static IReadOnlyList<StepPan?> Plan(IReadOnlyList<int?> instruments)
    {
        if (instruments.Any(instrument => instrument is < 0 or >= RythmizerScreen.InstrumentCount))
        {
            throw new ArgumentOutOfRangeException(nameof(instruments), "Index nástroje musí být 0–8.");
        }

        var plan = new StepPan?[instruments.Count];
        var salvoFromRight = true;
        var lastFillSide = 0.0;
        var step = 0;
        while (step < instruments.Count)
        {
            var fillEnd = step;
            while (fillEnd < instruments.Count && instruments[fillEnd] is { } instrument && FillInstruments.Contains(instrument))
            {
                fillEnd++;
            }

            if (fillEnd - step >= MinimumFillLength)
            {
                PlanFill(instruments, plan, step, fillEnd, ref salvoFromRight, ref lastFillSide);
                step = fillEnd;
                continue;
            }

            // Krátký úsek (nebo nástroj mimo přechody): rytmus, tomy na místo soupravy.
            var last = Math.Max(fillEnd, step + 1);
            for (var i = step; i < last; i++)
            {
                plan[i] = instruments[i] switch
                {
                    null => null,
                    Tom1 => new StepPan(-KitTomPan, PanRole.KitTom),
                    Tom2 => new StepPan(0, PanRole.KitTom),
                    Tom3 => new StepPan(KitTomPan, PanRole.KitTom),
                    _ => new StepPan(0, PanRole.Groove)
                };
            }

            step = last;
        }

        return plan;
    }

    private static void PlanFill(IReadOnlyList<int?> instruments, StepPan?[] plan, int start, int end, ref bool salvoFromRight, ref double lastFillSide)
    {
        var step = start;
        while (step < end)
        {
            var runEnd = step + 1;
            while (runEnd < end && instruments[runEnd] == instruments[step])
            {
                runEnd++;
            }

            var length = runEnd - step;
            if (length >= MinimumSalvoLength)
            {
                var from = salvoFromRight ? 1.0 : -1.0;
                for (var i = 0; i < length; i++)
                {
                    plan[step + i] = new StepPan(from - 2 * from * i / (length - 1), PanRole.Salvo);
                }

                lastFillSide = -from;
                salvoFromRight = !salvoFromRight;
            }
            else
            {
                for (var i = 0; i < length; i++)
                {
                    // Na opačnou stranu, než skončil předchozí úder přechodu; úplně první doleva.
                    var side = lastFillSide >= 0 ? -1.0 : 1.0;
                    plan[step + i] = new StepPan(side, PanRole.Alternate);
                    lastFillSide = side;
                }
            }

            step = runEnd;
        }
    }

    /// <summary>
    ///     Hlasitost levého a pravého kanálu podle polohy se zachováním výkonu: krajní poloha 64 + 0,
    ///     střed 45 + 45 (64/√2), takže úder při přejezdu neskočí v hlasitosti.
    /// </summary>
    public static (int Left, int Right) Volumes(double position)
    {
        var clamped = Math.Clamp(position, -1, 1);
        var angle = (clamped + 1) / 2 * Math.PI / 2;
        return ((int) Math.Round(64 * Math.Cos(angle)), (int) Math.Round(64 * Math.Sin(angle)));
    }
}
