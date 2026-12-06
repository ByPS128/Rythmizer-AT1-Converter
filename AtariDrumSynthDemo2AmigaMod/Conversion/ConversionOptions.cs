namespace AtariDrumSynthDemo2AmigaMod.Conversion;

/// <summary>Parametry příkazové řádky.</summary>
internal sealed record ConversionOptions(string VideoPath, string OutputDirectory, string FfmpegPath, string Note)
{
    public const string DefaultNote = "A-3";

    public const string Usage =
        """
        Převod Atari dema Rythmizer (video) na Amiga MOD.

        Použití: AtariDrumSynthDemo2AmigaMod [--video <cesta>] [--out <složka>] [--ffmpeg <cesta>] [--note <nota>]

          --video   záznam dema (výchozí Resources/demo-song.mp4 vedle programu)
          --out     výstupní složka (výchozí ./output): rythmizer-demo.mod, timeline.csv, samples/*.wav
          --ffmpeg  cesta k ffmpeg (výchozí ffmpeg z PATH)
          --note    nota, na kterou se vzorky převzorkují (výchozí A-3 = perioda 127, nejvyšší nota, kterou
                    skutečná Paula přehraje spolehlivě; B-3 dá o něco širší pásmo, ale je pod hranicí 124)
        """;

    public static ConversionOptions? Parse(IReadOnlyList<string> args)
    {
        var video = Path.Combine(AppContext.BaseDirectory, "Resources", "demo-song.mp4");
        var output = Path.Combine(Environment.CurrentDirectory, "output");
        var ffmpeg = "ffmpeg";
        var note = DefaultNote;
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--help" or "-h" or "/?":
                    return null;
                case "--video":
                    video = Value(args, ref i);
                    break;
                case "--out":
                    output = Value(args, ref i);
                    break;
                case "--ffmpeg":
                    ffmpeg = Value(args, ref i);
                    break;
                case "--note":
                    note = Value(args, ref i).ToUpperInvariant();
                    break;
                default:
                    throw new ArgumentException($"Neznámý parametr '{args[i]}'.");
            }
        }

        return new ConversionOptions(video, output, ffmpeg, note);
    }

    private static string Value(IReadOnlyList<string> args, ref int index)
    {
        if (index + 1 >= args.Count)
        {
            throw new ArgumentException($"Parametr {args[index]} potřebuje hodnotu.");
        }

        index++;
        return args[index];
    }
}
