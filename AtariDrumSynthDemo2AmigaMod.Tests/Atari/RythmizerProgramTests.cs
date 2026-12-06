using AtariDrumSynthDemo2AmigaMod.Atari;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Atari;

/// <summary>Rozbalení a rozbor skutečného programu; adresy podle Resources/rythmizer-at1-v2.md.</summary>
public sealed class RythmizerProgramTests
{
    private const int HhClosed = 0, HhAccent = 1, Snare = 2, BassDrum = 3, Tom1 = 4, Tom2 = 5, Tom3 = 6, WoodBlock = 7, Claps = 8;

    [Fact]
    public void Unpack_RunsTheBootLoaderLikeTheAtari()
    {
        var image = RythmizerTestData.Image;

        image.BootLoadAddress.Should().Be(0x0700);
        image.EntryAddress.Should().Be(0x2540);
        image.Records.Should().HaveCount(17);
        image.Records[0].Should().Be(new RelocationRecord(2, 0x1F33, 0x02E0));
        image.Records[2].Should().Be(new RelocationRecord(1008, 0x1B43, 0xB800));
        image.Records[3].Should().Be(new RelocationRecord(4913, 0x0805, 0x200B));
        image.Records.Skip(4).Should().OnlyContain(record => record.Length == 1 && record.DestinationStart == 0x2020);
        BytePattern.Word(image.Memory, 0x02E0).Should().Be(0x2540, "RUNAD ukazuje na start programu");
        BytePattern.Word(image.Memory, 0x02E2).Should().Be(0xB800, "INITAD ukazuje na obrazovku nahrávání");
        image.Memory[0x0805..0x1B36].Should().OnlyContain(value => value == 0, "zavaděč zdroj po kopii nuluje");
    }

    [Fact]
    public void Unpack_RejectsOtherPrograms()
    {
        byte[] other = [0xFF, 0xFF, 0x00, 0x20, 0x00, 0x20, 0x60, 0xE0, 0x02, 0xE1, 0x02, 0x00, 0x20];

        var unpack = () => RythmizerUnpacker.Unpack(XexFile.Parse(other));

        unpack.Should().Throw<InvalidDataException>().WithMessage("*není podporovaná verze*");
    }

    [Fact]
    public void Analyze_FindsDemoAndPlayLoop()
    {
        var program = RythmizerTestData.Program;

        program.EntryAddress.Should().Be(0x2540);
        program.KeyWaitAddress.Should().Be(0x25F5, "LDA CH ve smyčce STA CH / LDA CH / CMP #$FF / BEQ");
        program.DemoKeyCode.Should().Be(0x3A, "kód klávesy D");
        program.DemoTempo.Should().Be(8);
        program.DemoSnarePitch.Should().Be(1);
        program.DemoSnareTone.Should().Be(0x18);
        program.DemoAddress.Should().Be(0x2E5D);
        program.PlayFetchAddress.Should().Be(0x2A5A);
        program.DisplayListAddress.Should().Be(0x24F2);
    }

    [Fact]
    public void Analyze_MapsKeysToInstrumentRowsFromMarkerAddresses()
    {
        RythmizerTestData.Program.InstrumentByKey.Should().BeEquivalentTo(new Dictionary<int, int?>
        {
            [0x1F] = HhClosed,
            [0x1E] = HhAccent,
            [0x1A] = Snare,
            [0x21] = BassDrum,
            [0x18] = Tom1,
            [0x1D] = Tom2,
            [0x1B] = Tom3,
            [0x33] = WoodBlock,
            [0x35] = Claps,
            [0x07] = null
        });
    }

    [Fact]
    public void Analyze_DecodesAllDemoStepsUpToTheTerminator()
    {
        var image = RythmizerTestData.Image;
        var steps = RythmizerAnalyzer.Analyze(image).DemoSteps;

        steps.Should().HaveCount(1246);
        image.Memory[0x2E5D + steps.Count].Should().Be(0x64, "za demem je ukončovací bajt");
        steps.Take(16).Should().OnlyContain(step => step == Snare, "demo začíná vírem na snare");
        var counts = steps.GroupBy(step => step ?? -1).ToDictionary(group => group.Key, group => group.Count());
        counts.Should().BeEquivalentTo(new Dictionary<int, int>
        {
            [HhClosed] = 298, [HhAccent] = 35, [Snare] = 170, [BassDrum] = 359, [Tom1] = 58,
            [Tom2] = 50, [Tom3] = 56, [WoodBlock] = 104, [Claps] = 44, [-1] = 72
        });
    }

    [Fact]
    public void Analyze_ExplainsWhatIsMissingInAnotherVersion()
    {
        var image = RythmizerTestData.Image;

        // Jiná smyčka čekání na klávesu: CMP #$FE místo CMP #$FF.
        image.Memory[0x25F9].Should().Be(0xFF);
        image.Memory[0x25F9] = 0xFE;
        var analyze = () => RythmizerAnalyzer.Analyze(image);

        analyze.Should().Throw<InvalidDataException>().WithMessage("*chybí smyčka čekání na klávesu*");
    }
}
