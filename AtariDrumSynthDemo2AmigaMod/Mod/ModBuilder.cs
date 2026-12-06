namespace AtariDrumSynthDemo2AmigaMod.Mod;

/// <summary>Nástroj (vzorek), poloha ve stereu a noty v jednotlivých krocích.</summary>
/// <param name="StepInstruments">Pro každý krok index do <paramref name="Samples"/>, nebo null pro ticho.</param>
/// <param name="StepPans">Poloha úderu pro každý krok (−1 vlevo … +1 vpravo); null = všechno uprostřed (mono).</param>
internal sealed record SongDescription(
    string Title,
    IReadOnlyList<ModSample> Samples,
    IReadOnlyList<int?> StepInstruments,
    int Period,
    int Speed,
    int Bpm,
    IReadOnlyList<double>? StepPans = null);

/// <summary>
///     Sestaví modul: krok = řádek. Kanál 1 hraje vlevo a kanál 2 vpravo (Amiga má kanály 1 a 4 vlevo, 2 a 3 vpravo);
///     úder zazní v obou s hlasitostí podle polohy (efekt Cxx, bez efektu = 64), střed je 45 + 45. Zvuky dema se
///     nepřekrývají a nová nota v kanálu utne předchozí, stejně jako na Atari. Rychlost a BPM jsou efekt Fxx na
///     prvním řádku v kanálech 3 a 4. Za posledním krokem zbytek patternu mlčí a píseň se pak vrátí na začátek.
/// </summary>
internal static class ModBuilder
{
    public const int LeftChannel = 0;
    public const int RightChannel = 1;
    public const int SpeedChannel = 2;
    public const int BpmChannel = 3;
    public const int EffectSetVolume = 0xC;

    public static ModModule Build(SongDescription song)
    {
        if (song.StepInstruments.Count == 0)
        {
            throw new ArgumentException("Píseň nemá žádný krok.", nameof(song));
        }

        if (song.Speed is < 1 or > 31 || song.Bpm is < 32 or > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(song), $"Rychlost {song.Speed} musí být 1–31 a BPM {song.Bpm} 32–255 (jinak by Fxx znamenalo něco jiného).");
        }

        if (song.StepPans is not null && song.StepPans.Count != song.StepInstruments.Count)
        {
            throw new ArgumentException("Poloh ve stereu musí být stejně jako kroků.", nameof(song));
        }

        var module = new ModModule { Title = song.Title };
        module.Samples.AddRange(song.Samples);
        var patternCount = (song.StepInstruments.Count + ProTracker.RowsPerPattern - 1) / ProTracker.RowsPerPattern;
        for (var p = 0; p < patternCount; p++)
        {
            module.Patterns.Add(new ModPattern());
            module.Orders.Add(p);
        }

        for (var step = 0; step < song.StepInstruments.Count; step++)
        {
            if (song.StepInstruments[step] is not { } instrument)
            {
                continue;
            }

            if (instrument < 0 || instrument >= song.Samples.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(song), $"Krok {step} odkazuje na vzorek {instrument}, modul jich má {song.Samples.Count}.");
            }

            var (left, right) = StereoPlanner.Volumes(song.StepPans?[step] ?? 0);
            var pattern = module.Patterns[step / ProTracker.RowsPerPattern];
            var row = step % ProTracker.RowsPerPattern;
            pattern.Cells[row, LeftChannel] = Note(instrument, song.Period, left);
            pattern.Cells[row, RightChannel] = Note(instrument, song.Period, right);
        }

        var first = module.Patterns[0];
        first.Cells[0, SpeedChannel] = new ModCell(0, 0, ProTracker.EffectSetSpeed, song.Speed);
        first.Cells[0, BpmChannel] = new ModCell(0, 0, ProTracker.EffectSetSpeed, song.Bpm);
        return module;
    }

    /// <summary>Nota s hlasitostí; při hlasitosti 0 v kanálu nic nehraje, při 64 stačí výchozí hlasitost vzorku.</summary>
    private static ModCell Note(int instrument, int period, int volume) => volume switch
    {
        <= 0 => default,
        >= 64 => new ModCell(instrument + 1, period, 0, 0),
        _ => new ModCell(instrument + 1, period, EffectSetVolume, volume)
    };
}
