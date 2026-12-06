namespace AtariDrumSynthDemo2AmigaMod.Atari;

/// <summary>
///     Minimální PAL Atari 800XL pro běh programu, který dělá zvuk procesorem a POKEYem:
///     <list type="bullet">
///         <item>64 KB RAM, zápisy na $D200–$D2FF jdou do POKEY (zrcadleno po 16 B), ostatní I/O a ROM se ignorují,
///         čtení I/O vrací $FF.</item>
///         <item>Čas: řádky po 114 cyklech, CPU dostane jen volné cykly z <see cref="AnticTiming" />; na řádku 248
///         přijde VBI, jehož obsluha v OS spotřebuje <see cref="VbiCycles" /> cyklů CPU (OS se nespouští).</item>
///         <item>Volání do ROM OS ($C000 a výš) se vrátí hned (náhrada RTS), například SIOINV na začátku programu.</item>
///     </list>
/// </summary>
internal sealed class AtariMachine : IBus
{
    public const int RomStart = 0xC000;

    private readonly byte[] _memory;
    private readonly int[] _freeCycles;
    private readonly Pokey _pokey;
    private int _line;
    private long _lineStart;
    private int _freeUsed;
    private int _vbiDebt;

    public AtariMachine(byte[] memory, int[] freeCyclesPerLine, int vbiCycles, int sampleRate)
    {
        if (memory.Length != 0x10000 || freeCyclesPerLine.Length != AnticTiming.LinesPerFrame)
        {
            throw new ArgumentException("Paměť musí mít 64 KB a tabulka volných cyklů 312 řádků.");
        }

        _memory = memory;
        _freeCycles = freeCyclesPerLine;
        VbiCycles = vbiCycles;
        _pokey = new Pokey(sampleRate);
        Cpu = new Cpu6502(this);
    }

    public Cpu6502 Cpu { get; }

    public int VbiCycles { get; }

    public Pokey Pokey => _pokey;

    public byte[] Memory => _memory;

    /// <summary>Čas stroje v cyklech 1,79 MHz (řádky × 114 + poloha v řádku přepočtená z volných cyklů).</summary>
    public long CurrentCycle => _lineStart + _freeUsed * AnticTiming.CyclesPerLine / _freeCycles[_line];

    public double CurrentSeconds => CurrentCycle / Pokey.ClockHz;

    /// <summary>Vykoná jednu instrukci (nebo náhradu RTS za volání ROM) a posune čas.</summary>
    public void Step()
    {
        if (Cpu.PC >= RomStart)
        {
            ReturnFromRom();
            return;
        }

        Consume(Cpu.Step());
    }

    /// <summary>Doběhne zvuk do aktuálního času (volat před čtením vzorků).</summary>
    public void FlushAudio() => _pokey.RunUntil(CurrentCycle);

    public byte Read(int address)
    {
        address &= 0xFFFF;
        return address is >= 0xD000 and < 0xD800 ? (byte) 0xFF : _memory[address];
    }

    public void Write(int address, byte value)
    {
        address &= 0xFFFF;
        if ((address & 0xFF00) == 0xD200)
        {
            _pokey.RunUntil(CurrentCycle);
            _pokey.Write(address & 0x0F, value);
            return;
        }

        if (address is >= 0xD000 and < 0xD800 || address >= RomStart)
        {
            return;
        }

        _memory[address] = value;
    }

    private void ReturnFromRom()
    {
        var low = Read(0x0100 | ((Cpu.S + 1) & 0xFF));
        var high = Read(0x0100 | ((Cpu.S + 2) & 0xFF));
        Cpu.S = (Cpu.S + 2) & 0xFF;
        Cpu.PC = ((high << 8 | low) + 1) & 0xFFFF;
        Consume(6);
    }

    private void Consume(int cycles)
    {
        while (cycles > 0)
        {
            var available = _freeCycles[_line] - _freeUsed;
            if (available <= 0)
            {
                NextLine();
                continue;
            }

            if (_vbiDebt > 0)
            {
                var busy = Math.Min(available, _vbiDebt);
                _vbiDebt -= busy;
                _freeUsed += busy;
                continue;
            }

            var take = Math.Min(available, cycles);
            _freeUsed += take;
            cycles -= take;
        }
    }

    private void NextLine()
    {
        _lineStart += AnticTiming.CyclesPerLine;
        _line = (_line + 1) % AnticTiming.LinesPerFrame;
        _freeUsed = 0;
        if (_line == AnticTiming.VblankLine)
        {
            _vbiDebt += VbiCycles;
        }
    }
}
