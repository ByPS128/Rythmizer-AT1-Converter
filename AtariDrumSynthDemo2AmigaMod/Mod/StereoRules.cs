using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Mod;

/// <summary>
///     Pravidla stereo verze MODu. Platná definice je v Program.cs (<c>Program.Stereo</c>): změnit, přeložit, spustit
///     převod. Polohy jsou −1 = zcela vlevo, 0 = uprostřed, +1 = zcela vpravo.
/// </summary>
/// <param name="SalvoInstruments">Nástroje, jejichž řada za sebou tvoří salvu; v ní se údery střídají vlevo a vpravo.</param>
/// <param name="MinimumSalvoLength">Od kolika úderů těchto nástrojů za sebou jde o salvu (pauza nebo jiný nástroj řadu přeruší).</param>
/// <param name="SalvoWidth">Jak daleko od středu hrají údery salvy: 1 = zcela vlevo a vpravo, 0,5 = napůl.</param>
/// <param name="FirstSalvoStartsLeft">Lichý úder první salvy jde doleva a sudý doprava; false = naopak.</param>
/// <param name="NextSalvoStartsOpposite">Každá další salva začne na opačné straně než předchozí; false = všechny stejně.</param>
/// <param name="Positions">Poloha úderů mimo salvu podle nástroje; nástroj, který tu není, hraje uprostřed.</param>
internal sealed record StereoRules(
    IReadOnlySet<RythmizerInstrument> SalvoInstruments,
    int MinimumSalvoLength,
    double SalvoWidth,
    bool FirstSalvoStartsLeft,
    bool NextSalvoStartsOpposite,
    IReadOnlyDictionary<RythmizerInstrument, double> Positions)
{
    /// <summary>Hodnoty mimo rozsah by daly nesmyslné hlasitosti; chyba se ukáže hned při spuštění převodu.</summary>
    public void Validate()
    {
        if (MinimumSalvoLength < 1)
        {
            throw new ArgumentException($"Stereo: salva musí mít aspoň 1 úder (MinimumSalvoLength = {MinimumSalvoLength}).");
        }

        if (SalvoWidth is < 0 or > 1 || double.IsNaN(SalvoWidth))
        {
            throw new ArgumentException($"Stereo: šířka salvy musí být 0 až 1 (SalvoWidth = {SalvoWidth}).");
        }

        foreach (var (instrument, position) in Positions)
        {
            if (position is < -1 or > 1 || double.IsNaN(position))
            {
                throw new ArgumentException($"Stereo: poloha {instrument} musí být −1 až +1 (je {position}).");
            }
        }
    }
}
