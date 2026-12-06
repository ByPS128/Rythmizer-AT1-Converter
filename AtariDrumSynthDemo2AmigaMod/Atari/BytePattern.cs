namespace AtariDrumSynthDemo2AmigaMod.Atari;

/// <summary>
///     Hledání posloupnosti bajtů strojového kódu s volnými místy, například <c>"A9 ?? 85 CC"</c>
///     (<c>LDA #??, STA $CC</c>). Volná místa jsou operandy, které se z nálezu čtou.
/// </summary>
internal sealed class BytePattern
{
    private readonly int?[] _bytes;

    public BytePattern(string pattern)
    {
        _bytes = pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(token => token == "??" ? (int?) null : Convert.ToInt32(token, 16))
            .ToArray();
    }

    public int Length => _bytes.Length;

    public bool Matches(byte[] memory, int address)
    {
        if (address < 0 || address + _bytes.Length > memory.Length)
        {
            return false;
        }

        for (var i = 0; i < _bytes.Length; i++)
        {
            if (_bytes[i] is { } expected && memory[address + i] != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Všechny výskyty v rozsahu adres (konec bez).</summary>
    public IEnumerable<int> FindAll(byte[] memory, int from, int to)
    {
        for (var address = from; address + _bytes.Length <= Math.Min(to, memory.Length); address++)
        {
            if (Matches(memory, address))
            {
                yield return address;
            }
        }
    }

    /// <summary>Jediný výskyt v rozsahu; jinak výjimka s popisem, co se hledalo.</summary>
    public int FindSingle(byte[] memory, int from, int to, string what)
    {
        var hits = FindAll(memory, from, to).Take(2).ToList();
        return hits.Count switch
        {
            1 => hits[0],
            0 => throw new InvalidDataException($"V programu chybí {what}; tohle není podporovaná verze Rythmizer AT1."),
            _ => throw new InvalidDataException($"V programu je {what} víckrát; tohle není podporovaná verze Rythmizer AT1.")
        };
    }

    public static int Word(byte[] memory, int address) => memory[address] | memory[address + 1] << 8;
}
