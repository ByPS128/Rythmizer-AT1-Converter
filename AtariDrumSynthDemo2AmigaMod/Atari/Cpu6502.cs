namespace AtariDrumSynthDemo2AmigaMod.Atari;

/// <summary>Sběrnice, přes kterou procesor čte a zapisuje paměť a registry čipů.</summary>
internal interface IBus
{
    byte Read(int address);

    void Write(int address, byte value);
}

/// <summary>
///     Procesor NMOS 6502 (Atari: SALLY 6502C): všechny dokumentované instrukce s přesným počtem cyklů včetně +1 za
///     přechod stránky u čtení s indexem a +1/+2 u provedeného skoku. Nedokumentované opkódy vyhodí výjimku (Rythmizer
///     je nepoužívá). Přerušení se neemulují: obsluhu VBI operačního systému modeluje AtariMachine jako spotřebu času.
/// </summary>
internal sealed class Cpu6502(IBus bus)
{
    private const int FlagC = 0x01, FlagZ = 0x02, FlagI = 0x04, FlagD = 0x08, FlagB = 0x10, FlagU = 0x20, FlagV = 0x40, FlagN = 0x80;

    public int A { get; set; }

    public int X { get; set; }

    public int Y { get; set; }

    public int S { get; set; } = 0xFF;

    public int PC { get; set; }

    public int P { get; set; } = FlagU | FlagI;

    /// <summary>Vykoná jednu instrukci a vrátí počet jejích cyklů.</summary>
    public int Step()
    {
        var pc = PC;
        var opcode = bus.Read(PC);
        PC = (PC + 1) & 0xFFFF;
        switch (opcode)
        {
            // ---- načtení a uložení ----
            case 0xA9: return Lda(Immediate(), 2);
            case 0xA5: return Lda(bus.Read(ZeroPage()), 3);
            case 0xB5: return Lda(bus.Read(ZeroPageX()), 4);
            case 0xAD: return Lda(bus.Read(Absolute()), 4);
            case 0xBD: return Lda(bus.Read(AbsoluteIndexed(X, out var c1)), 4 + c1);
            case 0xB9: return Lda(bus.Read(AbsoluteIndexed(Y, out var c2)), 4 + c2);
            case 0xA1: return Lda(bus.Read(IndexedIndirect()), 6);
            case 0xB1: return Lda(bus.Read(IndirectIndexed(out var c3)), 5 + c3);
            case 0xA2: X = SetNz(Immediate()); return 2;
            case 0xA6: X = SetNz(bus.Read(ZeroPage())); return 3;
            case 0xB6: X = SetNz(bus.Read(ZeroPageY())); return 4;
            case 0xAE: X = SetNz(bus.Read(Absolute())); return 4;
            case 0xBE: X = SetNz(bus.Read(AbsoluteIndexed(Y, out var c4))); return 4 + c4;
            case 0xA0: Y = SetNz(Immediate()); return 2;
            case 0xA4: Y = SetNz(bus.Read(ZeroPage())); return 3;
            case 0xB4: Y = SetNz(bus.Read(ZeroPageX())); return 4;
            case 0xAC: Y = SetNz(bus.Read(Absolute())); return 4;
            case 0xBC: Y = SetNz(bus.Read(AbsoluteIndexed(X, out var c5))); return 4 + c5;
            case 0x85: bus.Write(ZeroPage(), (byte) A); return 3;
            case 0x95: bus.Write(ZeroPageX(), (byte) A); return 4;
            case 0x8D: bus.Write(Absolute(), (byte) A); return 4;
            case 0x9D: bus.Write(AbsoluteIndexed(X, out _), (byte) A); return 5;
            case 0x99: bus.Write(AbsoluteIndexed(Y, out _), (byte) A); return 5;
            case 0x81: bus.Write(IndexedIndirect(), (byte) A); return 6;
            case 0x91: bus.Write(IndirectIndexed(out _), (byte) A); return 6;
            case 0x86: bus.Write(ZeroPage(), (byte) X); return 3;
            case 0x96: bus.Write(ZeroPageY(), (byte) X); return 4;
            case 0x8E: bus.Write(Absolute(), (byte) X); return 4;
            case 0x84: bus.Write(ZeroPage(), (byte) Y); return 3;
            case 0x94: bus.Write(ZeroPageX(), (byte) Y); return 4;
            case 0x8C: bus.Write(Absolute(), (byte) Y); return 4;

            // ---- přesuny mezi registry a zásobník ----
            case 0xAA: X = SetNz(A); return 2;
            case 0xA8: Y = SetNz(A); return 2;
            case 0x8A: A = SetNz(X); return 2;
            case 0x98: A = SetNz(Y); return 2;
            case 0xBA: X = SetNz(S); return 2;
            case 0x9A: S = X; return 2;
            case 0x48: Push(A); return 3;
            case 0x08: Push(P | FlagB | FlagU); return 3;
            case 0x68: A = SetNz(Pull()); return 4;
            case 0x28: P = (Pull() & ~FlagB) | FlagU; return 4;

            // ---- aritmetika a logika ----
            case 0x69: Adc(Immediate()); return 2;
            case 0x65: Adc(bus.Read(ZeroPage())); return 3;
            case 0x75: Adc(bus.Read(ZeroPageX())); return 4;
            case 0x6D: Adc(bus.Read(Absolute())); return 4;
            case 0x7D: Adc(bus.Read(AbsoluteIndexed(X, out var c6))); return 4 + c6;
            case 0x79: Adc(bus.Read(AbsoluteIndexed(Y, out var c7))); return 4 + c7;
            case 0x61: Adc(bus.Read(IndexedIndirect())); return 6;
            case 0x71: Adc(bus.Read(IndirectIndexed(out var c8))); return 5 + c8;
            case 0xE9: Sbc(Immediate()); return 2;
            case 0xE5: Sbc(bus.Read(ZeroPage())); return 3;
            case 0xF5: Sbc(bus.Read(ZeroPageX())); return 4;
            case 0xED: Sbc(bus.Read(Absolute())); return 4;
            case 0xFD: Sbc(bus.Read(AbsoluteIndexed(X, out var c9))); return 4 + c9;
            case 0xF9: Sbc(bus.Read(AbsoluteIndexed(Y, out var c10))); return 4 + c10;
            case 0xE1: Sbc(bus.Read(IndexedIndirect())); return 6;
            case 0xF1: Sbc(bus.Read(IndirectIndexed(out var c11))); return 5 + c11;
            case 0x29: A = SetNz(A & Immediate()); return 2;
            case 0x25: A = SetNz(A & bus.Read(ZeroPage())); return 3;
            case 0x35: A = SetNz(A & bus.Read(ZeroPageX())); return 4;
            case 0x2D: A = SetNz(A & bus.Read(Absolute())); return 4;
            case 0x3D: A = SetNz(A & bus.Read(AbsoluteIndexed(X, out var c12))); return 4 + c12;
            case 0x39: A = SetNz(A & bus.Read(AbsoluteIndexed(Y, out var c13))); return 4 + c13;
            case 0x21: A = SetNz(A & bus.Read(IndexedIndirect())); return 6;
            case 0x31: A = SetNz(A & bus.Read(IndirectIndexed(out var c14))); return 5 + c14;
            case 0x09: A = SetNz(A | Immediate()); return 2;
            case 0x05: A = SetNz(A | bus.Read(ZeroPage())); return 3;
            case 0x15: A = SetNz(A | bus.Read(ZeroPageX())); return 4;
            case 0x0D: A = SetNz(A | bus.Read(Absolute())); return 4;
            case 0x1D: A = SetNz(A | bus.Read(AbsoluteIndexed(X, out var c15))); return 4 + c15;
            case 0x19: A = SetNz(A | bus.Read(AbsoluteIndexed(Y, out var c16))); return 4 + c16;
            case 0x01: A = SetNz(A | bus.Read(IndexedIndirect())); return 6;
            case 0x11: A = SetNz(A | bus.Read(IndirectIndexed(out var c17))); return 5 + c17;
            case 0x49: A = SetNz(A ^ Immediate()); return 2;
            case 0x45: A = SetNz(A ^ bus.Read(ZeroPage())); return 3;
            case 0x55: A = SetNz(A ^ bus.Read(ZeroPageX())); return 4;
            case 0x4D: A = SetNz(A ^ bus.Read(Absolute())); return 4;
            case 0x5D: A = SetNz(A ^ bus.Read(AbsoluteIndexed(X, out var c18))); return 4 + c18;
            case 0x59: A = SetNz(A ^ bus.Read(AbsoluteIndexed(Y, out var c19))); return 4 + c19;
            case 0x41: A = SetNz(A ^ bus.Read(IndexedIndirect())); return 6;
            case 0x51: A = SetNz(A ^ bus.Read(IndirectIndexed(out var c20))); return 5 + c20;
            case 0x24: Bit(bus.Read(ZeroPage())); return 3;
            case 0x2C: Bit(bus.Read(Absolute())); return 4;

            // ---- porovnání ----
            case 0xC9: Compare(A, Immediate()); return 2;
            case 0xC5: Compare(A, bus.Read(ZeroPage())); return 3;
            case 0xD5: Compare(A, bus.Read(ZeroPageX())); return 4;
            case 0xCD: Compare(A, bus.Read(Absolute())); return 4;
            case 0xDD: Compare(A, bus.Read(AbsoluteIndexed(X, out var c21))); return 4 + c21;
            case 0xD9: Compare(A, bus.Read(AbsoluteIndexed(Y, out var c22))); return 4 + c22;
            case 0xC1: Compare(A, bus.Read(IndexedIndirect())); return 6;
            case 0xD1: Compare(A, bus.Read(IndirectIndexed(out var c23))); return 5 + c23;
            case 0xE0: Compare(X, Immediate()); return 2;
            case 0xE4: Compare(X, bus.Read(ZeroPage())); return 3;
            case 0xEC: Compare(X, bus.Read(Absolute())); return 4;
            case 0xC0: Compare(Y, Immediate()); return 2;
            case 0xC4: Compare(Y, bus.Read(ZeroPage())); return 3;
            case 0xCC: Compare(Y, bus.Read(Absolute())); return 4;

            // ---- přičtení a odečtení jedničky ----
            case 0xE6: Modify(ZeroPage(), v => v + 1); return 5;
            case 0xF6: Modify(ZeroPageX(), v => v + 1); return 6;
            case 0xEE: Modify(Absolute(), v => v + 1); return 6;
            case 0xFE: Modify(AbsoluteIndexed(X, out _), v => v + 1); return 7;
            case 0xC6: Modify(ZeroPage(), v => v - 1); return 5;
            case 0xD6: Modify(ZeroPageX(), v => v - 1); return 6;
            case 0xCE: Modify(Absolute(), v => v - 1); return 6;
            case 0xDE: Modify(AbsoluteIndexed(X, out _), v => v - 1); return 7;
            case 0xE8: X = SetNz((X + 1) & 0xFF); return 2;
            case 0xC8: Y = SetNz((Y + 1) & 0xFF); return 2;
            case 0xCA: X = SetNz((X - 1) & 0xFF); return 2;
            case 0x88: Y = SetNz((Y - 1) & 0xFF); return 2;

            // ---- posuny a rotace ----
            case 0x0A: A = Asl(A); return 2;
            case 0x06: Modify(ZeroPage(), Asl); return 5;
            case 0x16: Modify(ZeroPageX(), Asl); return 6;
            case 0x0E: Modify(Absolute(), Asl); return 6;
            case 0x1E: Modify(AbsoluteIndexed(X, out _), Asl); return 7;
            case 0x4A: A = Lsr(A); return 2;
            case 0x46: Modify(ZeroPage(), Lsr); return 5;
            case 0x56: Modify(ZeroPageX(), Lsr); return 6;
            case 0x4E: Modify(Absolute(), Lsr); return 6;
            case 0x5E: Modify(AbsoluteIndexed(X, out _), Lsr); return 7;
            case 0x2A: A = Rol(A); return 2;
            case 0x26: Modify(ZeroPage(), Rol); return 5;
            case 0x36: Modify(ZeroPageX(), Rol); return 6;
            case 0x2E: Modify(Absolute(), Rol); return 6;
            case 0x3E: Modify(AbsoluteIndexed(X, out _), Rol); return 7;
            case 0x6A: A = Ror(A); return 2;
            case 0x66: Modify(ZeroPage(), Ror); return 5;
            case 0x76: Modify(ZeroPageX(), Ror); return 6;
            case 0x6E: Modify(Absolute(), Ror); return 6;
            case 0x7E: Modify(AbsoluteIndexed(X, out _), Ror); return 7;

            // ---- skoky ----
            case 0x4C: PC = Absolute(); return 3;
            case 0x6C:
            {
                // Chyba NMOS 6502: nepřímý skok přes hranici stránky čte vyšší bajt ze začátku téže stránky.
                var pointer = Absolute();
                var high = (pointer & 0xFF00) | ((pointer + 1) & 0x00FF);
                PC = bus.Read(pointer) | bus.Read(high) << 8;
                return 5;
            }
            case 0x20:
            {
                var target = Absolute();
                var returnAddress = (PC - 1) & 0xFFFF;
                Push(returnAddress >> 8);
                Push(returnAddress & 0xFF);
                PC = target;
                return 6;
            }
            case 0x60:
            {
                var low = Pull();
                var high = Pull();
                PC = ((high << 8 | low) + 1) & 0xFFFF;
                return 6;
            }
            case 0x40:
            {
                P = (Pull() & ~FlagB) | FlagU;
                var low = Pull();
                var high = Pull();
                PC = high << 8 | low;
                return 6;
            }
            case 0x00:
            {
                var returnAddress = (PC + 1) & 0xFFFF;
                Push(returnAddress >> 8);
                Push(returnAddress & 0xFF);
                Push(P | FlagB | FlagU);
                P |= FlagI;
                PC = bus.Read(0xFFFE) | bus.Read(0xFFFF) << 8;
                return 7;
            }
            case 0x10: return Branch((P & FlagN) == 0);
            case 0x30: return Branch((P & FlagN) != 0);
            case 0x50: return Branch((P & FlagV) == 0);
            case 0x70: return Branch((P & FlagV) != 0);
            case 0x90: return Branch((P & FlagC) == 0);
            case 0xB0: return Branch((P & FlagC) != 0);
            case 0xD0: return Branch((P & FlagZ) == 0);
            case 0xF0: return Branch((P & FlagZ) != 0);

            // ---- příznaky ----
            case 0x18: P &= ~FlagC; return 2;
            case 0x38: P |= FlagC; return 2;
            case 0x58: P &= ~FlagI; return 2;
            case 0x78: P |= FlagI; return 2;
            case 0xB8: P &= ~FlagV; return 2;
            case 0xD8: P &= ~FlagD; return 2;
            case 0xF8: P |= FlagD; return 2;
            case 0xEA: return 2;

            default:
                throw new InvalidOperationException($"Nedokumentovaný opkód ${opcode:X2} na ${pc:X4}.");
        }
    }

    // ---- adresování (PC ukazuje za opkód) ----

    private int Immediate()
    {
        var value = bus.Read(PC);
        PC = (PC + 1) & 0xFFFF;
        return value;
    }

    private int ZeroPage() => Immediate();

    private int ZeroPageX() => (Immediate() + X) & 0xFF;

    private int ZeroPageY() => (Immediate() + Y) & 0xFF;

    private int Absolute()
    {
        var low = Immediate();
        return low | Immediate() << 8;
    }

    private int AbsoluteIndexed(int index, out int pageCross)
    {
        var baseAddress = Absolute();
        var address = (baseAddress + index) & 0xFFFF;
        pageCross = (baseAddress & 0xFF00) != (address & 0xFF00) ? 1 : 0;
        return address;
    }

    private int IndexedIndirect()
    {
        var pointer = (Immediate() + X) & 0xFF;
        return bus.Read(pointer) | bus.Read((pointer + 1) & 0xFF) << 8;
    }

    private int IndirectIndexed(out int pageCross)
    {
        var pointer = Immediate();
        var baseAddress = bus.Read(pointer) | bus.Read((pointer + 1) & 0xFF) << 8;
        var address = (baseAddress + Y) & 0xFFFF;
        pageCross = (baseAddress & 0xFF00) != (address & 0xFF00) ? 1 : 0;
        return address;
    }

    // ---- operace ----

    private int Lda(int value, int cycles)
    {
        A = SetNz(value);
        return cycles;
    }

    private int SetNz(int value)
    {
        value &= 0xFF;
        P = (P & ~(FlagN | FlagZ)) | (value & FlagN) | (value == 0 ? FlagZ : 0);
        return value;
    }

    private void Push(int value)
    {
        bus.Write(0x0100 | S, (byte) value);
        S = (S - 1) & 0xFF;
    }

    private int Pull()
    {
        S = (S + 1) & 0xFF;
        return bus.Read(0x0100 | S);
    }

    private void Modify(int address, Func<int, int> operation)
    {
        var value = bus.Read(address);
        bus.Write(address, (byte) SetNz(operation(value)));
    }

    private int Asl(int value)
    {
        P = (P & ~FlagC) | ((value >> 7) & FlagC);
        return SetNz(value << 1);
    }

    private int Lsr(int value)
    {
        P = (P & ~FlagC) | (value & FlagC);
        return SetNz(value >> 1);
    }

    private int Rol(int value)
    {
        var carry = P & FlagC;
        P = (P & ~FlagC) | ((value >> 7) & FlagC);
        return SetNz(value << 1 | carry);
    }

    private int Ror(int value)
    {
        var carry = (P & FlagC) << 7;
        P = (P & ~FlagC) | (value & FlagC);
        return SetNz(value >> 1 | carry);
    }

    private void Bit(int value)
    {
        P = (P & ~(FlagN | FlagV | FlagZ)) | (value & (FlagN | FlagV)) | ((A & value) == 0 ? FlagZ : 0);
    }

    private void Compare(int register, int value)
    {
        var result = register - value;
        P = (P & ~FlagC) | (result >= 0 ? FlagC : 0);
        SetNz(result);
    }

    private void Adc(int value)
    {
        var carry = P & FlagC;
        if ((P & FlagD) == 0)
        {
            var sum = A + value + carry;
            P = (P & ~(FlagC | FlagV)) | (sum > 0xFF ? FlagC : 0) | ((~(A ^ value) & (A ^ sum) & 0x80) != 0 ? FlagV : 0);
            A = SetNz(sum);
            return;
        }

        // Desítková sčítání jako NMOS 6502: Z z binárního součtu, N a V z mezivýsledku.
        var binary = (A + value + carry) & 0xFF;
        var low = (A & 0x0F) + (value & 0x0F) + carry;
        if (low > 9)
        {
            low += 6;
        }

        var high = (A >> 4) + (value >> 4) + (low > 0x0F ? 1 : 0);
        var intermediate = (high << 4) & 0xFF;
        P = (P & ~(FlagN | FlagV | FlagZ | FlagC)) | (binary == 0 ? FlagZ : 0) | (intermediate & FlagN) |
            ((~(A ^ value) & (A ^ intermediate) & 0x80) != 0 ? FlagV : 0);
        if (high > 9)
        {
            high += 6;
        }

        if (high > 0x0F)
        {
            P |= FlagC;
        }

        A = ((high << 4) | (low & 0x0F)) & 0xFF;
    }

    private void Sbc(int value)
    {
        var borrow = 1 - (P & FlagC);
        var difference = A - value - borrow;
        var overflow = ((A ^ value) & (A ^ difference) & 0x80) != 0;
        if ((P & FlagD) == 0)
        {
            P = (P & ~(FlagC | FlagV)) | (difference >= 0 ? FlagC : 0) | (overflow ? FlagV : 0);
            A = SetNz(difference);
            return;
        }

        // Desítkové odčítání NMOS 6502: příznaky z binárního rozdílu.
        var low = (A & 0x0F) - (value & 0x0F) - borrow;
        var high = (A >> 4) - (value >> 4);
        if (low < 0)
        {
            low -= 6;
            high--;
        }

        if (high < 0)
        {
            high -= 6;
        }

        P = (P & ~(FlagC | FlagV)) | (difference >= 0 ? FlagC : 0) | (overflow ? FlagV : 0);
        SetNz(difference);
        A = ((high << 4) | (low & 0x0F)) & 0xFF;
    }

    private int Branch(bool condition)
    {
        var offset = (sbyte) Immediate();
        if (!condition)
        {
            return 2;
        }

        var target = (PC + offset) & 0xFFFF;
        var cycles = (target & 0xFF00) != (PC & 0xFF00) ? 4 : 3;
        PC = target;
        return cycles;
    }
}
