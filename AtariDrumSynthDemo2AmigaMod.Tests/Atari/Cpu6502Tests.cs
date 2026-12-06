using AtariDrumSynthDemo2AmigaMod.Atari;
using FluentAssertions;
using NSubstitute;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Atari;

public sealed class Cpu6502Tests
{
    private const int FlagC = 0x01, FlagZ = 0x02, FlagI = 0x04, FlagB = 0x10, FlagV = 0x40, FlagN = 0x80;

    /// <summary>Procesor nad 64 KB RAM s programem od $2000.</summary>
    private static (Cpu6502 Cpu, Ram Ram) Machine(params byte[] program)
    {
        var ram = new Ram();
        program.CopyTo(ram.Memory, 0x2000);
        return (new Cpu6502(ram) { PC = 0x2000 }, ram);
    }

    private static int Run(Cpu6502 cpu, int instructions)
    {
        var cycles = 0;
        for (var i = 0; i < instructions; i++)
        {
            cycles += cpu.Step();
        }

        return cycles;
    }

    [Theory]
    [InlineData(0x00, FlagZ)]
    [InlineData(0x80, FlagN)]
    [InlineData(0x41, 0)]
    public void LdaImmediate_SetsAccumulatorAndFlagsInTwoCycles(byte value, int flags)
    {
        var (cpu, _) = Machine(0xA9, value);

        var cycles = cpu.Step();

        cycles.Should().Be(2);
        cpu.A.Should().Be(value);
        (cpu.P & (FlagN | FlagZ)).Should().Be(flags);
    }

    [Theory]
    [InlineData(0x10, 4)] // $2050 + $10: stejná stránka
    [InlineData(0xC0, 5)] // $2050 + $C0 = $2110: přechod stránky stojí cyklus navíc
    public void LdaAbsoluteX_AddsCycleOnPageCross(byte x, int expectedCycles)
    {
        var (cpu, ram) = Machine(0xBD, 0x50, 0x20);
        cpu.X = x;
        ram.Memory[0x2050 + x] = 0x77;

        var cycles = cpu.Step();

        cycles.Should().Be(expectedCycles);
        cpu.A.Should().Be(0x77);
    }

    [Fact]
    public void StaAbsoluteX_AlwaysTakesFiveCycles()
    {
        var (cpu, ram) = Machine(0x9D, 0x50, 0x20, 0x9D, 0xF0, 0x20);
        cpu.A = 0x42;
        cpu.X = 0x20;

        Run(cpu, 1).Should().Be(5);
        Run(cpu, 1).Should().Be(5);
        ram.Memory[0x2070].Should().Be(0x42);
        ram.Memory[0x2110].Should().Be(0x42);
    }

    [Fact]
    public void LdaIndirectY_ReadsPointerFromZeroPageAndAddsPageCross()
    {
        var (cpu, ram) = Machine(0xB1, 0xCC);
        ram.Memory[0xCC] = 0xF0;
        ram.Memory[0xCD] = 0x30;
        ram.Memory[0x3110] = 0x5A;
        cpu.Y = 0x20;

        cpu.Step().Should().Be(6);
        cpu.A.Should().Be(0x5A);
    }

    [Fact]
    public void ZeroPageIndexed_WrapsWithinZeroPage()
    {
        var (cpu, ram) = Machine(0xB5, 0xF0);
        ram.Memory[0x10] = 0x99;
        cpu.X = 0x20;

        cpu.Step().Should().Be(4);
        cpu.A.Should().Be(0x99);
    }

    [Fact]
    public void JmpIndirect_ReadsHighByteFromSamePageLikeNmos6502()
    {
        var (cpu, ram) = Machine(0x6C, 0xFF, 0x10);
        ram.Memory[0x10FF] = 0x34;
        ram.Memory[0x1000] = 0x12;
        ram.Memory[0x1100] = 0x56;

        cpu.Step().Should().Be(5);
        cpu.PC.Should().Be(0x1234);
    }

    [Theory]
    [InlineData(0xD0, 0, 0x2000, 2)] // BNE nevykonán (Z = 1)
    [InlineData(0xD0, FlagZ, 0x2000, 3)] // BNE na téže stránce
    [InlineData(0xD0, FlagZ, 0x20F0, 4)] // BNE přes hranici stránky
    public void Branch_CyclesDependOnTakenAndPageCross(byte opcode, int clearedFlag, int at, int expectedCycles)
    {
        var (cpu, ram) = Machine();
        ram.Memory[at] = opcode;
        ram.Memory[at + 1] = 0x20;
        cpu.PC = at;
        cpu.P = (cpu.P | FlagZ) & ~clearedFlag;

        cpu.Step().Should().Be(expectedCycles);
        cpu.PC.Should().Be(expectedCycles == 2 ? at + 2 : at + 2 + 0x20);
    }

    [Fact]
    public void Jsr_PushesReturnAddressMinusOneHighByteFirst()
    {
        var bus = Substitute.For<IBus>();
        bus.Read(0x2000).Returns((byte) 0x20);
        bus.Read(0x2001).Returns((byte) 0x34);
        bus.Read(0x2002).Returns((byte) 0x12);
        var cpu = new Cpu6502(bus) { PC = 0x2000, S = 0xFF };

        var cycles = cpu.Step();

        cycles.Should().Be(6);
        cpu.PC.Should().Be(0x1234);
        cpu.S.Should().Be(0xFD);
        Received.InOrder(() =>
        {
            bus.Write(0x01FF, 0x20);
            bus.Write(0x01FE, 0x02);
        });
    }

    [Fact]
    public void JsrAndRts_ReturnBehindTheCall()
    {
        var (cpu, ram) = Machine(0x20, 0x00, 0x30, 0xEA);
        ram.Memory[0x3000] = 0x60;

        Run(cpu, 2).Should().Be(12);
        cpu.PC.Should().Be(0x2003);
        cpu.S.Should().Be(0xFF);
    }

    [Fact]
    public void IncAbsolute_ReadModifyWriteStoresResultOnce()
    {
        var bus = Substitute.For<IBus>();
        bus.Read(0x2000).Returns((byte) 0xEE);
        bus.Read(0x2001).Returns((byte) 0x00);
        bus.Read(0x2002).Returns((byte) 0x30);
        bus.Read(0x3000).Returns((byte) 0xFF);
        var cpu = new Cpu6502(bus) { PC = 0x2000 };

        cpu.Step().Should().Be(6);

        bus.Received(1).Write(0x3000, 0x00);
        bus.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IBus.Write)).Should().Be(1);
        (cpu.P & FlagZ).Should().Be(FlagZ);
    }

    [Theory]
    [InlineData(0x50, 0x50, 0, 0xA0, FlagV | FlagN)]
    [InlineData(0xFF, 0x01, 0, 0x00, FlagC | FlagZ)]
    [InlineData(0x10, 0x20, FlagC, 0x31, 0)]
    public void AdcBinary_SetsCarryAndOverflow(byte a, byte value, int carryIn, int expected, int flags)
    {
        var (cpu, _) = Machine(0x69, value);
        cpu.A = a;
        cpu.P = (cpu.P & ~FlagC) | carryIn;

        cpu.Step();

        cpu.A.Should().Be(expected);
        (cpu.P & (FlagC | FlagZ | FlagV | FlagN)).Should().Be(flags);
    }

    [Theory]
    [InlineData(0x50, 0xF0, 0x60, 0)]
    [InlineData(0x50, 0xB0, 0xA0, FlagV | FlagN)]
    [InlineData(0x50, 0x30, 0x20, FlagC)]
    public void SbcBinary_BorrowIsInvertedCarry(byte a, byte value, int expected, int flags)
    {
        var (cpu, _) = Machine(0x38, 0xE9, value);
        cpu.A = a;

        Run(cpu, 2);

        cpu.A.Should().Be(expected);
        (cpu.P & (FlagC | FlagZ | FlagV | FlagN)).Should().Be(flags);
    }

    [Theory]
    [InlineData(0x15, 0x27, 0x42, false)]
    [InlineData(0x99, 0x01, 0x00, true)]
    [InlineData(0x58, 0x46, 0x04, true)]
    public void AdcDecimal_AddsBcd(byte a, byte value, int expected, bool carry)
    {
        var (cpu, _) = Machine(0xF8, 0x18, 0x69, value);
        cpu.A = a;

        Run(cpu, 3);

        cpu.A.Should().Be(expected);
        (cpu.P & FlagC).Should().Be(carry ? FlagC : 0);
    }

    [Theory]
    [InlineData(0x42, 0x15, 0x27, true)]
    [InlineData(0x00, 0x01, 0x99, false)]
    public void SbcDecimal_SubtractsBcd(byte a, byte value, int expected, bool carry)
    {
        var (cpu, _) = Machine(0xF8, 0x38, 0xE9, value);
        cpu.A = a;

        Run(cpu, 3);

        cpu.A.Should().Be(expected);
        (cpu.P & FlagC).Should().Be(carry ? FlagC : 0);
    }

    [Theory]
    [InlineData(0x40, 0x40, FlagC | FlagZ)]
    [InlineData(0x40, 0x41, FlagN)]
    [InlineData(0x41, 0x40, FlagC)]
    public void Cmp_SetsCarryWhenAccumulatorIsNotLess(byte a, byte value, int flags)
    {
        var (cpu, _) = Machine(0xC9, value);
        cpu.A = a;

        cpu.Step();

        cpu.A.Should().Be(a);
        (cpu.P & (FlagC | FlagZ | FlagN)).Should().Be(flags);
    }

    [Fact]
    public void RolAndRor_RotateThroughCarry()
    {
        var (cpu, _) = Machine(0x38, 0x2A, 0x6A, 0x6A);
        cpu.A = 0x80;

        Run(cpu, 2);
        cpu.A.Should().Be(0x01);
        (cpu.P & FlagC).Should().Be(FlagC);

        Run(cpu, 1);
        cpu.A.Should().Be(0x80);
        (cpu.P & FlagC).Should().Be(FlagC);

        Run(cpu, 1);
        cpu.A.Should().Be(0xC0);
        (cpu.P & FlagC).Should().Be(0);
    }

    [Fact]
    public void Bit_CopiesBits7And6AndTestsAnd()
    {
        var (cpu, ram) = Machine(0x2C, 0x00, 0x30);
        ram.Memory[0x3000] = 0xC0;
        cpu.A = 0x01;

        cpu.Step().Should().Be(4);

        (cpu.P & (FlagN | FlagV | FlagZ)).Should().Be(FlagN | FlagV | FlagZ);
    }

    [Fact]
    public void PhpAndPlp_PushBreakFlagButDoNotRestoreIt()
    {
        var (cpu, ram) = Machine(0x08, 0x28);
        cpu.P = 0x20 | FlagC;

        Run(cpu, 1).Should().Be(3);
        ram.Memory[0x01FF].Should().Be((byte) (0x20 | FlagB | FlagC));

        Run(cpu, 1).Should().Be(4);
        cpu.P.Should().Be(0x20 | FlagC);
    }

    [Fact]
    public void Brk_PushesStateAndJumpsThroughIrqVector()
    {
        var (cpu, ram) = Machine(0x00);
        ram.Memory[0xFFFE] = 0x00;
        ram.Memory[0xFFFF] = 0x40;
        cpu.P = 0x20;

        cpu.Step().Should().Be(7);

        cpu.PC.Should().Be(0x4000);
        (cpu.P & FlagI).Should().Be(FlagI);
        ram.Memory[0x01FF].Should().Be(0x20);
        ram.Memory[0x01FE].Should().Be(0x02);
        ram.Memory[0x01FD].Should().Be((byte) (0x20 | FlagB));
    }

    [Fact]
    public void UndocumentedOpcode_Throws()
    {
        var (cpu, _) = Machine(0x02);

        var step = () => cpu.Step();

        step.Should().Throw<InvalidOperationException>().WithMessage("*$02*$2000*");
    }

    /// <summary>
    ///     Zpožďovací smyčka Rythmizeru ($271E, bajty z programu): 256 × INY/CPY/BNE uvnitř, tempo ($2002 = 8) × vně.
    ///     Ruční součet: 2 + 2 + 8 × 1791 + 8 × (2 + 4) + 7 × 3 + 2 + RTS 6 = 14 409 cyklů, s JSR 14 415.
    /// </summary>
    [Fact]
    public void RythmizerDelayLoop_TakesExactlyTheHandCountedCycles()
    {
        // Volání z $3000: na $2002 je proměnná tempa, program od $2000 by ji přepsal.
        var (cpu, ram) = Machine();
        byte[] call = [0x20, 0x1E, 0x27];
        call.CopyTo(ram.Memory, 0x3000);
        byte[] delay = [0xA2, 0x00, 0xA0, 0x00, 0xC8, 0xC0, 0x00, 0xD0, 0xFB, 0xE8, 0xEC, 0x02, 0x20, 0xD0, 0xF5, 0x60];
        delay.CopyTo(ram.Memory, 0x271E);
        ram.Memory[0x2002] = 8;
        cpu.PC = 0x3000;

        var cycles = 0;
        for (var steps = 0; cpu.PC != 0x3003; steps++)
        {
            steps.Should().BeLessThan(10_000, "smyčka se musí vrátit za 2 + 8 × 1029 instrukcí");
            cycles += cpu.Step();
        }

        cycles.Should().Be(14415);
    }

    private sealed class Ram : IBus
    {
        public byte[] Memory { get; } = new byte[0x10000];

        public byte Read(int address) => Memory[address & 0xFFFF];

        public void Write(int address, byte value) => Memory[address & 0xFFFF] = value;
    }
}
