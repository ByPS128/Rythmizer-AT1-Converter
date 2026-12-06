using AtariDrumSynthDemo2AmigaMod.Mod;
using AtariDrumSynthDemo2AmigaMod.Video;
using ModPlayer.SongLoaders;

namespace AtariDrumSynthDemo2AmigaMod.Verify;

/// <summary>
///     Vzorky z ověřovaného MODu podle nástroje, jejich frekvence při přehrání na PAL Amize a hlasitost úderu v levém
///     (kanál 1) a pravém (kanál 2) kanálu pro každý krok.
/// </summary>
internal sealed record ModSamples(IReadOnlyDictionary<int, sbyte[]> ByInstrument, double NominalRate, IReadOnlyDictionary<int, (int Left, int Right)> StepVolumes)
{
    /// <summary>Poloha −1 (vlevo) … +1 (vpravo) podle hlasitostí se zachováním výkonu (stejně jako StereoPlanner).</summary>
    public static double Position(double left, double right) => Math.Atan2(right, left) * 4 / Math.PI - 1;

    /// <summary>
    ///     Načte MOD loaderem ModPlayeru (nezávislá implementace čtení formátu). Vzorek se k nástroji přiřadí podle jména
    ///     (jména vzorků jsou názvy řádků Rythmizeru), frekvence podle periody první noty.
    /// </summary>
    public static ModSamples Load(string modPath)
    {
        var song = SongLoader.LoadFromFile(modPath);
        var byInstrument = new Dictionary<int, sbyte[]>();
        for (var i = 1; i < song.InstrumentsCount; i++)
        {
            var instrument = song.Instruments[i];
            if (instrument is null || instrument.Length <= 0)
            {
                continue;
            }

            var row = Array.IndexOf(RythmizerScreen.RowNames, instrument.Name.TrimEnd('\0').Trim());
            if (row >= 0)
            {
                byInstrument[row] = instrument.Data.Take(instrument.Length).Select(value => unchecked((sbyte) value)).ToArray();
            }
        }

        var period = song.Patterns.SelectMany(pattern => pattern.Row).SelectMany(row => row.Note).Select(note => note.Period).FirstOrDefault(value => value > 0);
        if (period <= 0)
        {
            throw new InvalidDataException($"MOD '{modPath}' nemá žádnou notu.");
        }

        // Krok = pořadí v písni × 64 + řádek; hlasitost noty = efekt Cxx, jinak výchozí hlasitost vzorku.
        var volumes = new Dictionary<int, (int Left, int Right)>();
        for (var order = 0; order < song.Length; order++)
        {
            var pattern = song.Patterns[song.Orders[order]];
            for (var row = 0; row < song.RowsPerPattern; row++)
            {
                var notes = pattern.Row[row].Note;
                var left = NoteVolume(notes[0], song);
                var right = NoteVolume(notes[1], song);
                if (left > 0 || right > 0)
                {
                    volumes[order * song.RowsPerPattern + row] = (left, right);
                }
            }
        }

        return new ModSamples(byInstrument, ProTracker.PaulaClockPal / period, volumes);
    }

    private static int NoteVolume(ModPlayer.Models.NoteData note, ModPlayer.Models.Song song)
    {
        if (note.Period <= 0 || note.InstrumentNumber <= 0)
        {
            return 0;
        }

        return note.Effect == 0xC ? note.EffectParameters : song.Instruments[note.InstrumentNumber].Volume;
    }
}
