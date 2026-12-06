namespace AtariDrumSynthDemo2AmigaMod.Video;

/// <summary>
///     Nástroje Rythmizeru. Hodnota je index nástroje v celém převodu: řádek na obrazovce (RythmizerScreen.RowNames),
///     pořadí vzorků v MODu i číslo v názvu WAV (o 1 větší).
/// </summary>
internal enum RythmizerInstrument
{
    HhClosed = 0,
    HhAccent = 1,
    Snare = 2,
    BassDrum = 3,
    Tom1 = 4,
    Tom2 = 5,
    Tom3 = 6,
    WoodBlock = 7,
    Claps = 8
}
