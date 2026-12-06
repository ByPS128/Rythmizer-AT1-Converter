namespace AtariDrumSynthDemo2AmigaMod.Atari;

/// <summary>Jeden záznam bootovacího rozbalovače: blok se zkopíruje odzadu na cíl a zdroj se vynuluje.</summary>
internal sealed record RelocationRecord(int Length, int SourceStart, int DestinationStart);

/// <summary>Paměť programu tak, jak vypadá těsně po rozbalení, před skokem na jeho start.</summary>
internal sealed record RythmizerImage(byte[] Memory, int BootLoadAddress, IReadOnlyList<RelocationRecord> Records, int EntryAddress);

/// <summary>
///     Statické rozbalení XEX Rythmizeru AT1 (v2) bez emulátoru, přesně jako to udělá Atari:
///     <list type="number">
///         <item>DOS nahraje segmenty, RUNAD ukazuje na kopírovací kód: N stránek ze zdroje na <c>$0700</c>.</item>
///         <item>Na <c>$0700</c> je bootovací obraz kazety (hlavička: počet záznamů, počet bloků, load, init) a za
///         hlavičkou zavaděč, který podle tabulky záznamů rozmístí bloky (kopie odzadu, zdroj se nuluje) a skočí na
///         start programu.</item>
///     </list>
///     Každý krok se ověřuje vzorem strojového kódu; jiný program skončí srozumitelnou chybou. Mapa adres:
///     Resources/rythmizer-at1-v2.md.
/// </summary>
internal static class RythmizerUnpacker
{
    // LDY #0 / LDX #pages / LDA src,Y / STA dst,Y / INY / BNE / INC hi(src) / INC hi(dst) / DEX / BNE
    private static readonly BytePattern PageCopy = new("A0 00 A2 ?? B9 ?? ?? 99 ?? ?? C8 D0 F7 EE ?? ?? EE ?? ?? CA D0 EE");

    // LDA #<table / STA $80 / LDA #>table / STA $81 : ukazatel na tabulku záznamů
    private static readonly BytePattern TablePointer = new("A9 ?? 85 80 A9 ?? 85 81");

    // INX / CPX count : počet záznamů je v bajtu na zadané adrese (první bajt bootovací hlavičky)
    private static readonly BytePattern RecordCount = new("E8 EC ?? ??");

    // JSR xxxx / JMP start : konec zavaděče
    private static readonly BytePattern FinalJump = new("20 ?? ?? 4C ?? ??");

    public static RythmizerImage Unpack(XexFile xex)
    {
        var memory = xex.LoadIntoMemory();
        var run = xex.RunAddress ?? throw new InvalidDataException("XEX nemá RUNAD, nevím, kde začíná.");
        if (!PageCopy.Matches(memory, run))
        {
            throw new InvalidDataException($"Na RUNAD ${run:X4} není kopírovací kód bootovacího obrazu; tohle není podporovaná verze Rythmizer AT1.");
        }

        var pages = memory[run + 3];
        var source = BytePattern.Word(memory, run + 5);
        var destination = BytePattern.Word(memory, run + 8);
        Array.Copy(memory, source, memory, destination, pages * 256);

        // Bootovací hlavička: [počet záznamů/příznak, bloků, load lo, load hi, init lo, init hi], kód od load + 6.
        var bootLoad = BytePattern.Word(memory, destination + 2);
        if (bootLoad != destination)
        {
            throw new InvalidDataException($"Bootovací obraz se nahrává na ${bootLoad:X4}, ale kopíruje se na ${destination:X4}.");
        }

        var loaderStart = bootLoad + 6;
        var loaderEnd = loaderStart + 0x100;
        var tableAt = TablePointer.FindSingle(memory, loaderStart, loaderEnd, "ukazatel na tabulku záznamů zavaděče");
        var table = memory[tableAt + 1] | memory[tableAt + 5] << 8;
        var countAt = RecordCount.FindSingle(memory, loaderStart, loaderEnd, "počet záznamů zavaděče");
        var count = memory[BytePattern.Word(memory, countAt + 2)];

        var records = new List<RelocationRecord>();
        for (var i = 0; i < count; i++)
        {
            var at = table + 6 * i;
            var length = BytePattern.Word(memory, at);
            var destinationEnd = BytePattern.Word(memory, at + 2);
            var sourceEnd = BytePattern.Word(memory, at + 4);
            if (length == 0 || destinationEnd - length + 1 < 0 || sourceEnd - length + 1 < 0)
            {
                throw new InvalidDataException($"Záznam {i} zavaděče je neplatný (délka {length}).");
            }

            for (var k = 0; k < length; k++)
            {
                memory[destinationEnd - k] = memory[sourceEnd - k];
                memory[sourceEnd - k] = 0;
            }

            records.Add(new RelocationRecord(length, sourceEnd - length + 1, destinationEnd - length + 1));
        }

        // Zavaděč končí JSR na obrazovku nahrávání a JMP na start programu.
        var jumps = FinalJump.FindAll(memory, loaderStart, table).ToList();
        if (jumps.Count == 0)
        {
            throw new InvalidDataException("Zavaděč nekončí skokem na program.");
        }

        var entry = BytePattern.Word(memory, jumps[^1] + 4);
        return new RythmizerImage(memory, bootLoad, records, entry);
    }
}
