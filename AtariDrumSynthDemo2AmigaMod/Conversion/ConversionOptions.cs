namespace AtariDrumSynthDemo2AmigaMod.Conversion;

/// <summary>Odkud se demo bere.</summary>
internal enum InputKind
{
    /// <summary>Záznam obrazovky se zvukem (YouTube): značky, počítadlo a zvuk z videa.</summary>
    Video,

    /// <summary>Program Rythmizer AT1 (XEX): data dema z kódu, zvuk z vlastního emulátoru 6502 + POKEY.</summary>
    Xex
}

/// <summary>Parametry příkazové řádky. <see cref="Input" /> je null, když vstup nebyl zadán (aplikace se zeptá).</summary>
internal sealed record ConversionOptions(InputKind? Input, string VideoPath, string XexPath, string OutputDirectory, string FfmpegPath, string Note)
{
    public const string DefaultNote = "A-3";

    public const string Usage =
        """
        Převod dema Rythmizer AT1 (Atari 8-bit) na Amiga MOD.

        Použití: AtariDrumSynthDemo2AmigaMod [--input video|xex] [--video <cesta>] [--xex <cesta>] [--out <složka>] [--ffmpeg <cesta>] [--note <nota>]

          --input   vstup: video = záznam obrazovky se zvukem, xex = samotný program Rythmizer AT1;
                    bez parametru se aplikace zeptá
          --video   záznam dema (výchozí Resources/demo-song.mp4 vedle programu)
          --xex     program (výchozí Resources/rythmizer-at1-v2.xex vedle programu)
          --out     výstupní složka (výchozí ./output): rythmizer-demo-<vstup>.mod, rythmizer-demo-<vstup>-stereo.mod,
                    timeline-<vstup>.csv, samples-<vstup>/*.wav
          --ffmpeg  cesta k ffmpeg pro vstup video (výchozí ffmpeg z PATH)
          --note    nota, na kterou se vzorky převzorkují (výchozí A-3 = perioda 127, nejvyšší nota, kterou
                    skutečná Paula přehraje spolehlivě; B-3 dá o něco širší pásmo, ale je pod hranicí 124)
        """;

    /// <summary>Krátký název vstupu v názvech výstupních souborů.</summary>
    public static string Suffix(InputKind input) => input switch
    {
        InputKind.Video => "video",
        InputKind.Xex => "xex",
        _ => throw new ArgumentOutOfRangeException(nameof(input))
    };

    public static InputKind ParseInput(string value) => value.Trim().ToLowerInvariant() switch
    {
        "video" or "1" => InputKind.Video,
        "xex" or "atari" or "2" => InputKind.Xex,
        _ => throw new ArgumentException($"Neznámý vstup '{value}', zadej video nebo xex.")
    };

    public static ConversionOptions? Parse(IReadOnlyList<string> args)
    {
        InputKind? input = null;
        var video = Path.Combine(AppContext.BaseDirectory, "Resources", "demo-song.mp4");
        var xex = Path.Combine(AppContext.BaseDirectory, "Resources", "rythmizer-at1-v2.xex");
        var output = Path.Combine(Environment.CurrentDirectory, "output");
        var ffmpeg = "ffmpeg";
        var note = DefaultNote;
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--help" or "-h" or "/?":
                    return null;
                case "--input":
                    input = ParseInput(Value(args, ref i));
                    break;
                case "--video":
                    video = Value(args, ref i);
                    break;
                case "--xex":
                    xex = Value(args, ref i);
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

        return new ConversionOptions(input, video, xex, output, ffmpeg, note);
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
