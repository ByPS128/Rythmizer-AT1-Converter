namespace AtariDrumSynthDemo2AmigaMod.Video;

/// <summary>
///     Rozložení obrazovky programu Rythmizer (Munsie 1986) tak, jak je zachycená ve videu 336×240 px
///     (textový režim Atari, buňky 8×8 px). Souřadnice jsou změřené na snímcích videa, viz docs/plans/mod-export.md.
/// </summary>
internal static class RythmizerScreen
{
    public const int CellSize = 8;

    /// <summary>Sloupec, ve kterém Rythmizer při přehrávání ukazuje značku ● u právě hraného nástroje.</summary>
    public const int MarkerColumnX = 32;

    /// <summary>Řádek značky prvního nástroje (1>HH CLOSED); další nástroje jsou vždy o buňku níž.</summary>
    public const int FirstMarkerRowY = 32;

    /// <summary>Devět nástrojů a řádek *>SKIP A BEAT.</summary>
    public const int MarkerRowCount = 10;

    /// <summary>Počet nástrojů, které hrají zvuk (bez SKIP A BEAT).</summary>
    public const int InstrumentCount = 9;

    /// <summary>Index řádku SKIP A BEAT.</summary>
    public const int SkipRow = 9;

    /// <summary>Levý horní roh první číslice počítadla STEP NUMBER (5 číslic v inverzním písmu).</summary>
    public const int StepCounterX = 136;

    public const int StepCounterY = 168;

    public const int StepCounterDigits = 5;

    /// <summary>
    ///     Průměrný jas buňky se značkou je 65,5 až 71,5, bez značky 0 (změřeno na všech snímcích). Práh 50 je
    ///     bezpečně mezi; původní práh 68 ležel uprostřed hodnot svítící značky.
    /// </summary>
    public const double MarkerLitThreshold = 50;

    /// <summary>Jas, nad kterým je pixel počítadla světlý (pozadí inverzního písma).</summary>
    public const byte GlyphBrightThreshold = 100;

    /// <summary>Kolik pixelů smí číslice počítadla odlišovat od písma ROM (komprese videu občas změní jeden).</summary>
    public const int MaxGlyphMismatch = 2;

    public static readonly string[] RowNames =
    [
        "HH CLOSED", "HH ACCENT", "SNARE", "BASS DRUM", "TOM 1", "TOM 2", "TOM 3", "WOOD BLOCK", "CLAPS", "SKIP A BEAT"
    ];

    /// <summary>
    ///     Číslice 0–9 vestavěného písma Atari 400/800/XL (interní kódy 16–25), 8 bajtů na znak, nejvyšší bit vlevo.
    ///     Počítadlo je zobrazené inverzně: nastavený bit písma je na obrazovce tmavý pixel.
    /// </summary>
    public static readonly byte[][] DigitGlyphs =
    [
        [0x00, 0x3C, 0x66, 0x6E, 0x76, 0x66, 0x3C, 0x00], // 0
        [0x00, 0x18, 0x38, 0x18, 0x18, 0x18, 0x7E, 0x00], // 1
        [0x00, 0x3C, 0x66, 0x0C, 0x18, 0x30, 0x7E, 0x00], // 2
        [0x00, 0x7E, 0x0C, 0x18, 0x0C, 0x66, 0x3C, 0x00], // 3
        [0x00, 0x0C, 0x1C, 0x3C, 0x6C, 0x7E, 0x0C, 0x00], // 4
        [0x00, 0x7E, 0x60, 0x7C, 0x06, 0x66, 0x3C, 0x00], // 5
        [0x00, 0x3C, 0x60, 0x7C, 0x66, 0x66, 0x3C, 0x00], // 6
        [0x00, 0x7E, 0x06, 0x0C, 0x18, 0x30, 0x30, 0x00], // 7
        [0x00, 0x3C, 0x66, 0x3C, 0x66, 0x66, 0x3C, 0x00], // 8
        [0x00, 0x3C, 0x66, 0x3E, 0x06, 0x0C, 0x38, 0x00] // 9
    ];
}
