using System.Text;
using AtariDrumSynthDemo2AmigaMod.Conversion;

namespace AtariDrumSynthDemo2AmigaMod;

/// <summary>
///     Převod Atari dema Rythmizer (záznam obrazovky se zvukem) na Amiga MOD. Postup a naměřené hodnoty:
///     docs/plans/mod-export.md, použití: README.md.
/// </summary>
internal static class Program
{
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

            return ConversionPipeline.Run(options, Console.Out);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or InvalidOperationException or InvalidDataException)
        {
            Console.Error.WriteLine($"Chyba: {exception.Message}");
            return 1;
        }
    }
}
