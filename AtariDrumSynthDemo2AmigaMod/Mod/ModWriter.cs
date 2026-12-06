using System.Text;

namespace AtariDrumSynthDemo2AmigaMod.Mod;

/// <summary>
///     Zápis modulu ve formátu ProTracker M.K.:
///     název (20 B), 31 hlaviček vzorků (30 B), délka písně, bajt 127, pořadí patternů (128 B), „M.K.“,
///     patterny (64 řádků × 4 kanály × 4 B) a data vzorků (8 bitů se znaménkem). Vícebajtová čísla jsou big-endian
///     a délky vzorků ve slovech (2 B).
/// </summary>
internal static class ModWriter
{
    private const int TitleLength = 20;
    private const int SampleNameLength = 22;

    /// <summary>Bajt za délkou písně; ProTracker tam zapisuje 127.</summary>
    private const byte RestartByte = 127;

    public static void Write(ModModule module, Stream output)
    {
        Validate(module);
        using var writer = new BinaryWriter(output, Encoding.ASCII, leaveOpen: true);
        writer.Write(Text(module.Title, TitleLength));
        for (var i = 0; i < ProTracker.MaxSamples; i++)
        {
            if (i < module.Samples.Count)
            {
                var sample = module.Samples[i];
                writer.Write(Text(sample.Name, SampleNameLength));
                WriteWord(writer, sample.Data.Length / 2);
                writer.Write((byte) (sample.FineTune & 0x0F));
                writer.Write((byte) sample.Volume);
                WriteWord(writer, sample.LoopStartBytes / 2);
                WriteWord(writer, sample.LoopLengthBytes > 0 ? sample.LoopLengthBytes / 2 : 1);
            }
            else
            {
                writer.Write(new byte[SampleNameLength]);
                WriteWord(writer, 0);
                writer.Write((byte) 0);
                writer.Write((byte) 0);
                WriteWord(writer, 0);
                WriteWord(writer, 1);
            }
        }

        writer.Write((byte) module.Orders.Count);
        writer.Write(RestartByte);
        for (var i = 0; i < ProTracker.MaxOrders; i++)
        {
            writer.Write((byte) (i < module.Orders.Count ? module.Orders[i] : 0));
        }

        writer.Write("M.K."u8.ToArray());
        foreach (var pattern in module.Patterns)
        {
            for (var row = 0; row < ProTracker.RowsPerPattern; row++)
            {
                for (var channel = 0; channel < ProTracker.Channels; channel++)
                {
                    var cell = pattern.Cells[row, channel];
                    writer.Write((byte) ((cell.Sample & 0xF0) | ((cell.Period >> 8) & 0x0F)));
                    writer.Write((byte) (cell.Period & 0xFF));
                    writer.Write((byte) (((cell.Sample & 0x0F) << 4) | (cell.Effect & 0x0F)));
                    writer.Write((byte) cell.EffectParameter);
                }
            }
        }

        foreach (var sample in module.Samples)
        {
            foreach (var value in sample.Data)
            {
                writer.Write(unchecked((byte) value));
            }
        }
    }

    public static void Validate(ModModule module)
    {
        CheckText(module.Title, TitleLength, "Název modulu");
        if (module.Samples.Count > ProTracker.MaxSamples)
        {
            throw new InvalidOperationException($"Modul má {module.Samples.Count} vzorků, M.K. jich unese {ProTracker.MaxSamples}.");
        }

        foreach (var sample in module.Samples)
        {
            CheckText(sample.Name, SampleNameLength, "Název vzorku");
            if (sample.Data.Length % 2 != 0 || sample.Data.Length > ProTracker.MaxSampleBytes)
            {
                throw new InvalidOperationException($"Vzorek '{sample.Name}' má {sample.Data.Length} B; délka musí být sudá a nejvýš {ProTracker.MaxSampleBytes} B.");
            }

            if (sample.Volume is < 0 or > 64)
            {
                throw new InvalidOperationException($"Vzorek '{sample.Name}': hlasitost {sample.Volume} je mimo 0–64.");
            }

            if (sample.FineTune is < -8 or > 7)
            {
                throw new InvalidOperationException($"Vzorek '{sample.Name}': jemné ladění {sample.FineTune} je mimo −8 až 7.");
            }

            if (sample.LoopStartBytes % 2 != 0 || sample.LoopLengthBytes % 2 != 0 || sample.LoopStartBytes + sample.LoopLengthBytes > sample.Data.Length)
            {
                throw new InvalidOperationException($"Vzorek '{sample.Name}': smyčka musí být ve slovech a uvnitř vzorku.");
            }
        }

        if (module.Patterns.Count is 0 or > ProTracker.MaxPatterns)
        {
            throw new InvalidOperationException($"Modul má {module.Patterns.Count} patternů, M.K. potřebuje 1 až {ProTracker.MaxPatterns}.");
        }

        if (module.Orders.Count is 0 or > ProTracker.MaxOrders)
        {
            throw new InvalidOperationException($"Pořadí patternů má {module.Orders.Count} položek, povoleno je 1 až {ProTracker.MaxOrders}.");
        }

        if (module.Orders.Any(order => order < 0 || order >= module.Patterns.Count))
        {
            throw new InvalidOperationException("Pořadí patternů odkazuje na neexistující pattern.");
        }

        // Přehrávače počítají patterny jako nejvyšší číslo v pořadí + 1; nepoužitý pattern na konci by se ztratil.
        if (module.Orders.Max() != module.Patterns.Count - 1)
        {
            throw new InvalidOperationException("Poslední pattern musí být v pořadí patternů použitý.");
        }

        foreach (var pattern in module.Patterns)
        {
            foreach (var cell in pattern.Cells)
            {
                if (cell.Sample is < 0 or > ProTracker.MaxSamples || cell.Sample > module.Samples.Count || cell.Period is < 0 or > 0xFFF ||
                    cell.Effect is < 0 or > 0xF || cell.EffectParameter is < 0 or > 0xFF)
                {
                    throw new InvalidOperationException($"Neplatná buňka patternu: {cell}.");
                }
            }
        }
    }

    private static byte[] Text(string text, int length)
    {
        var bytes = new byte[length];
        Encoding.ASCII.GetBytes(text, 0, text.Length, bytes, 0);
        return bytes;
    }

    private static void CheckText(string text, int maxLength, string what)
    {
        if (text.Length > maxLength || text.Any(c => c is < ' ' or > '~'))
        {
            throw new InvalidOperationException($"{what} '{text}' musí mít nejvýš {maxLength} tisknutelných znaků ASCII.");
        }
    }

    private static void WriteWord(BinaryWriter writer, int value)
    {
        writer.Write((byte) ((value >> 8) & 0xFF));
        writer.Write((byte) (value & 0xFF));
    }
}
