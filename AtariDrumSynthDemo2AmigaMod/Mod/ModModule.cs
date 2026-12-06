namespace AtariDrumSynthDemo2AmigaMod.Mod;

/// <summary>Vzorek modulu. Délky jsou v bajtech (v souboru se ukládají ve slovech).</summary>
/// <param name="FineTune">Jemné ladění −8 až 7.</param>
/// <param name="LoopLengthBytes">0 = bez smyčky (v souboru se zapíše délka smyčky 1 slovo, konvence ProTrackeru).</param>
internal sealed record ModSample(string Name, sbyte[] Data, int Volume = 64, int FineTune = 0, int LoopStartBytes = 0, int LoopLengthBytes = 0);

/// <summary>Jedna buňka patternu (nota a efekt v jednom kanálu na jednom řádku).</summary>
/// <param name="Sample">Číslo vzorku 1–31, 0 = beze změny.</param>
/// <param name="Period">Perioda noty, 0 = žádná nota.</param>
internal readonly record struct ModCell(int Sample, int Period, int Effect, int EffectParameter);

internal sealed class ModPattern
{
    public ModCell[,] Cells { get; } = new ModCell[ProTracker.RowsPerPattern, ProTracker.Channels];
}

/// <summary>Modul ProTracker M.K. (4 kanály, 31 vzorků).</summary>
internal sealed class ModModule
{
    public string Title { get; init; } = "";

    public List<ModSample> Samples { get; } = [];

    public List<ModPattern> Patterns { get; } = [];

    /// <summary>Pořadí patternů (song position list).</summary>
    public List<int> Orders { get; } = [];
}
