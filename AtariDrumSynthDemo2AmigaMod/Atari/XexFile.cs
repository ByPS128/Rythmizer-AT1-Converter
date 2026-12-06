namespace AtariDrumSynthDemo2AmigaMod.Atari;

/// <summary>Jeden segment binárního souboru Atari DOS (XEX): adresa a data.</summary>
internal sealed record XexSegment(int Start, byte[] Data)
{
    public int End => Start + Data.Length - 1;
}

/// <summary>
///     Binární soubor Atari DOS (XEX): hlavička <c>FF FF</c>, pak segmenty <c>start, konec, data</c> (little-endian,
///     konec včetně). Mezi segmenty smí znovu být <c>FF FF</c>. Segment na <c>$02E0</c> je RUNAD, na <c>$02E2</c> INITAD.
/// </summary>
internal sealed class XexFile
{
    public const int RunAddressVector = 0x02E0;
    public const int InitAddressVector = 0x02E2;

    private XexFile(IReadOnlyList<XexSegment> segments)
    {
        Segments = segments;
    }

    public IReadOnlyList<XexSegment> Segments { get; }

    /// <summary>Adresa ze segmentu RUNAD (poslední zápis), nebo null.</summary>
    public int? RunAddress => VectorValue(RunAddressVector);

    public static XexFile Parse(byte[] bytes)
    {
        if (bytes.Length < 6 || bytes[0] != 0xFF || bytes[1] != 0xFF)
        {
            throw new InvalidDataException("Soubor není XEX: chybí úvodní FF FF.");
        }

        var segments = new List<XexSegment>();
        var position = 2;
        while (position < bytes.Length)
        {
            // Opakovaná hlavička FF FF smí stát i na samém konci souboru.
            if (position + 2 <= bytes.Length && bytes[position] == 0xFF && bytes[position + 1] == 0xFF)
            {
                position += 2;
                continue;
            }

            if (position + 4 > bytes.Length)
            {
                throw new InvalidDataException($"XEX končí uprostřed hlavičky segmentu (offset {position}).");
            }

            var start = bytes[position] | bytes[position + 1] << 8;

            var end = bytes[position + 2] | bytes[position + 3] << 8;
            if (end < start)
            {
                throw new InvalidDataException($"Segment XEX na offsetu {position} končí (${end:X4}) před svým začátkem (${start:X4}).");
            }

            var length = end - start + 1;
            if (position + 4 + length > bytes.Length)
            {
                throw new InvalidDataException($"Segment XEX ${start:X4}–${end:X4} je delší než zbytek souboru.");
            }

            segments.Add(new XexSegment(start, bytes.AsSpan(position + 4, length).ToArray()));
            position += 4 + length;
        }

        if (segments.Count == 0)
        {
            throw new InvalidDataException("XEX nemá žádný segment.");
        }

        return new XexFile(segments);
    }

    /// <summary>Paměť 64 KB se všemi segmenty nahranými v pořadí souboru (jako binární zavaděč DOSu).</summary>
    public byte[] LoadIntoMemory()
    {
        var memory = new byte[0x10000];
        foreach (var segment in Segments)
        {
            segment.Data.CopyTo(memory, segment.Start);
        }

        return memory;
    }

    private int? VectorValue(int vector)
    {
        int? value = null;
        foreach (var segment in Segments)
        {
            if (segment.Start <= vector && segment.End >= vector + 1)
            {
                var offset = vector - segment.Start;
                value = segment.Data[offset] | segment.Data[offset + 1] << 8;
            }
        }

        return value;
    }
}
