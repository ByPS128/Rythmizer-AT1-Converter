using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Atari;

/// <summary>Co se z programu Rythmizer AT1 vyčte bez spouštění (adresy podle Resources/rythmizer-at1-v2.md).</summary>
/// <param name="KeyWaitAddress">Instrukce <c>LDA CH</c> ve smyčce čekání na klávesu v režimu RECORD.</param>
/// <param name="PlayFetchAddress">Instrukce <c>LDA ($CC),Y</c>, kterou PLAY smyčka čte další krok (začátek kroku).</param>
/// <param name="InstrumentByKey">Kód klávesy → nástroj 0–8 (pořadí řádků obrazovky), null = SKIP A BEAT.</param>
/// <param name="DemoSteps">Kroky dema: nástroj 0–8, nebo null pro pauzu (SKIP A BEAT).</param>
internal sealed record RythmizerProgram(
    int EntryAddress,
    int KeyWaitAddress,
    int DemoKeyCode,
    int DemoTempo,
    int DemoSnarePitch,
    int DemoSnareTone,
    int DemoAddress,
    int PlayFetchAddress,
    int DisplayListAddress,
    IReadOnlyDictionary<int, int?> InstrumentByKey,
    IReadOnlyList<int?> DemoSteps);

/// <summary>
///     Statický rozbor rozbaleného Rythmizeru AT1. Všechno se čte ze strojového kódu podle vzorů, takže jiná verze
///     programu neprojde potichu, ale skončí chybou s popisem, co chybí.
/// </summary>
internal static class RythmizerAnalyzer
{
    /// <summary>Kód Atari klávesnice, kterým CH ($02FC) hlásí, že žádná klávesa není stisknutá.</summary>
    public const int NoKey = 0xFF;

    public const int KeyCodeAddress = 0x02FC;

    // STA CH / LDA CH / CMP #$FF / BEQ zpět: čekání na klávesu
    private static readonly BytePattern KeyWait = new("8D FC 02 AD FC 02 C9 FF F0 F9");

    // CMP #key / BNE / LDA #1 / STA $200A / JSR / LDA #tempo / STA $2002 / LDA #pitch / STA $2006 / LDA #tone / STA $2005
    private static readonly BytePattern DemoKey = new("C9 ?? D0 ?? A9 01 8D 0A 20 20 ?? ?? A9 ?? 8D 02 20 A9 ?? 8D 06 20 A9 ?? 8D 05 20");

    // LDA $200A / BEQ / LDA #<demo / STA $CC / LDA #>demo / STA $CD / RTS: ukazatel na data podle příznaku dema
    private static readonly BytePattern DemoPointer = new("AD 0A 20 F0 ?? A9 ?? 85 CC A9 ?? 85 CD 60");

    // LDY #0 / LDA ($CC),Y / CMP #key / BNE +6 / JSR: začátek dispečera PLAY smyčky (stejné čtení bez BNE +6 má i
    // načítání vzoru z disku, proto vzor pokračuje první položkou dispečera)
    private static readonly BytePattern PlayFetch = new("A0 00 B1 CC C9 ?? D0 06 20");

    // CMP #key / BNE +6 / JSR rutina / JMP pokračování: jedna položka dispečera
    private static readonly BytePattern DispatchEntry = new("C9 ?? D0 06 20 ?? ?? 4C ?? ??");

    // LDA #>dl / STA SDLSTH / LDA #<dl / STA SDLSTL
    private static readonly BytePattern DisplayList = new("A9 ?? 8D 31 02 A9 ?? 8D 30 02");

    // LDA #$54 / STA značka: rutina nástroje rozsvítí svou značku ●
    private static readonly BytePattern MarkerOn = new("A9 54 8D ?? ??");

    public static RythmizerProgram Analyze(RythmizerImage image)
    {
        var memory = image.Memory;
        var entry = image.EntryAddress;
        const int codeEnd = 0x3400;

        var keyWait = KeyWait.FindSingle(memory, entry, codeEnd, "smyčka čekání na klávesu") + 3;
        var demoKey = DemoKey.FindSingle(memory, entry, codeEnd, "obsluha klávesy D (DEMONSTRATION)");
        var demoPointer = DemoPointer.FindSingle(memory, entry, codeEnd, "ukazatel na data dema");
        var demoAddress = memory[demoPointer + 6] | memory[demoPointer + 10] << 8;
        var displayListAt = DisplayList.FindSingle(memory, entry, codeEnd, "nastavení display listu");
        var displayList = memory[displayListAt + 6] | memory[displayListAt + 1] << 8;

        var fetch = PlayFetch.FindSingle(memory, entry, codeEnd, "čtení kroku v PLAY smyčce");
        var firstLms = FirstLoadMemoryScan(memory, displayList);
        var instrumentByKey = new Dictionary<int, int?>();
        for (var at = fetch + 4; DispatchEntry.Matches(memory, at); at += DispatchEntry.Length)
        {
            var key = memory[at + 1];
            var routine = BytePattern.Word(memory, at + 5);
            instrumentByKey[key] = InstrumentOfRoutine(memory, routine, firstLms);
        }

        if (instrumentByKey.Values.Count(value => value is not null) != RythmizerScreen.InstrumentCount)
        {
            throw new InvalidDataException($"Dispečer PLAY smyčky má {instrumentByKey.Count} položek, nenašel jsem všech {RythmizerScreen.InstrumentCount} nástrojů.");
        }

        var steps = new List<int?>();
        for (var address = demoAddress; address < 0x10000 && instrumentByKey.TryGetValue(memory[address], out var instrument); address++)
        {
            steps.Add(instrument);
        }

        if (steps.Count == 0)
        {
            throw new InvalidDataException($"Na adrese dema ${demoAddress:X4} nejsou žádné kroky.");
        }

        return new RythmizerProgram(
            entry,
            keyWait,
            memory[demoKey + 1],
            memory[demoKey + 13],
            memory[demoKey + 18],
            memory[demoKey + 23],
            demoAddress,
            fetch + 2,
            displayList,
            instrumentByKey,
            steps);
    }

    /// <summary>Adresa obrazovky z první instrukce display listu s LMS (bit 6) a textovým/grafickým módem.</summary>
    private static int FirstLoadMemoryScan(byte[] memory, int displayList)
    {
        for (var address = displayList; address < displayList + 32; address++)
        {
            var instruction = memory[address];
            if ((instruction & 0x0F) >= 2 && (instruction & 0x40) != 0)
            {
                return BytePattern.Word(memory, address + 1);
            }

            if ((instruction & 0x0F) == 1)
            {
                break;
            }
        }

        throw new InvalidDataException($"Display list na ${displayList:X4} nemá řádek s adresou obrazovky (LMS).");
    }

    /// <summary>
    ///     Nástroj rutiny podle adresy, na kterou rozsvítí značku: obrazovka má řádky po 40 B od prvního LMS, nástroje
    ///     jsou na řádcích 1–9 ve sloupci 3. Rutina bez značky (SKIP A BEAT) vrací null.
    /// </summary>
    private static int? InstrumentOfRoutine(byte[] memory, int routine, int screenStart)
    {
        if (!MarkerOn.Matches(memory, routine))
        {
            return null;
        }

        var marker = BytePattern.Word(memory, routine + 3);
        var offset = marker - screenStart;
        var row = offset / 40 - 1;
        if (offset % 40 != 3 || row < 0 || row >= RythmizerScreen.InstrumentCount)
        {
            throw new InvalidDataException($"Rutina ${routine:X4} rozsvěcuje značku na ${marker:X4}, mimo řádky nástrojů.");
        }

        return row;
    }
}
