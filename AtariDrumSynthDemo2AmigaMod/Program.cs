using System.Text;
using AtariDrumSynthDemo2AmigaMod.Conversion;
using AtariDrumSynthDemo2AmigaMod.Mod;
using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod;

/// <summary>
///     Převod Atari dema Rythmizer na Amiga MOD ze dvou vstupů: záznam obrazovky se zvukem, nebo samotný program (XEX)
///     ve vlastním emulátoru. Postup a naměřené hodnoty: docs/plans/mod-export.md (video), docs/plans/xex-input.md
///     (XEX), použití: README.md.
/// </summary>
internal static class Program
{
    /// <summary>
    ///     Pravidla stereo verze MODu (<c>rythmizer-demo-*-stereo.mod</c>; mono verze hraje vše uprostřed). Uprav, přelož
    ///     a spusť převod znovu. Dohodnuto s Petrem 6. 12. 2026 po poslechu:
    ///     <list type="bullet">
    ///         <item>Všechno hraje uprostřed, BASS DRUM vždy.</item>
    ///         <item>Cik-cak dělají jen salvy bubnů: aspoň 3 kroky za sebou jen ze SNARE a TOM 1–3 (bubny se smějí
    ///         měnit). Liché údery zcela vlevo, sudé zcela vpravo, další salva naopak.</item>
    ///         <item>Hranice 3: v demu je 157× samotný buben (snare v rytmu) a 28× dvojice bubnů, ty zůstanou uprostřed;
    ///         salv je 11 (3 až 20 úderů).</item>
    ///     </list>
    ///     Polohy: −1 = zcela vlevo, 0 = uprostřed, +1 = zcela vpravo. Úder mimo salvu jde posunout v <c>Positions</c>,
    ///     například <c>[RythmizerInstrument.HhClosed] = -0.3</c> dá zavřený hi-hat kousek doleva.
    /// </summary>
    internal static readonly StereoRules Stereo = new(
        SalvoInstruments: new HashSet<RythmizerInstrument>
        {
            RythmizerInstrument.Snare, RythmizerInstrument.Tom1, RythmizerInstrument.Tom2, RythmizerInstrument.Tom3
        },
        MinimumSalvoLength: 3,
        SalvoWidth: 1.0,
        FirstSalvoStartsLeft: true,
        NextSalvoStartsOpposite: true,
        Positions: new Dictionary<RythmizerInstrument, double>());

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            var options = ConversionOptions.Parse(args);
            if (options is null)
            {
                Console.WriteLine(ConversionOptions.Usage);
                return 0;
            }

            if (options.Input is null)
            {
                options = options with { Input = AskForInput(options) };
            }

            return ConversionPipeline.Run(options, Stereo, Console.Out);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or InvalidOperationException or InvalidDataException)
        {
            Console.Error.WriteLine($"Chyba: {exception.Message}");
            return 1;
        }
    }

    /// <summary>Zeptá se v konzoli, který vstup zpracovat; bez konzole (přesměrovaný vstup) chce parametr --input.</summary>
    private static InputKind AskForInput(ConversionOptions options)
    {
        if (Console.IsInputRedirected)
        {
            throw new ArgumentException("Není zadaný vstup: použij --input video nebo --input xex.");
        }

        Console.WriteLine("Který vstup zpracovat?");
        Console.WriteLine($"  1 = video: záznam obrazovky se zvukem ({options.VideoPath})");
        Console.WriteLine($"  2 = Atari program Rythmizer AT1: data dema a zvuk z emulátoru ({options.XexPath})");
        while (true)
        {
            Console.Write("Volba [1/2]: ");
            var answer = Console.ReadLine();
            if (answer is null)
            {
                throw new ArgumentException("Konzole se zavřela bez volby vstupu.");
            }

            try
            {
                return ConversionOptions.ParseInput(answer);
            }
            catch (ArgumentException)
            {
                Console.WriteLine("Napiš 1 (video), nebo 2 (Atari program).");
            }
        }
    }
}
