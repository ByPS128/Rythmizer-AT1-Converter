using AtariDrumSynthDemo2AmigaMod.Atari;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Atari;

public sealed class XexFileTests
{
    [Fact]
    public void Parse_ReadsSegmentsRepeatedHeaderAndRunAddress()
    {
        byte[] bytes =
        [
            0xFF, 0xFF, 0x00, 0x20, 0x02, 0x20, 1, 2, 3,
            0xFF, 0xFF, 0xE0, 0x02, 0xE1, 0x02, 0x00, 0x20
        ];

        var xex = XexFile.Parse(bytes);

        xex.Segments.Should().HaveCount(2);
        xex.Segments[0].Start.Should().Be(0x2000);
        xex.Segments[0].End.Should().Be(0x2002);
        xex.RunAddress.Should().Be(0x2000);
        xex.LoadIntoMemory()[0x2000..0x2003].Should().Equal(1, 2, 3);
    }

    [Fact]
    public void RunAddress_IsNullWithoutRunadSegment()
    {
        XexFile.Parse([0xFF, 0xFF, 0x00, 0x20, 0x00, 0x20, 0xEA]).RunAddress.Should().BeNull();
    }

    [Theory]
    [InlineData(new byte[] { 0x00, 0x00, 0x00, 0x20, 0x00, 0x20, 0xEA }, "*FF FF*")]
    [InlineData(new byte[] { 0xFF, 0xFF, 0x00, 0x20, 0xFF, 0x1F, 0xEA }, "*před svým začátkem*")]
    [InlineData(new byte[] { 0xFF, 0xFF, 0x00, 0x20, 0x10, 0x20, 0xEA }, "*delší než zbytek*")]
    [InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF }, "*žádný segment*")]
    [InlineData(new byte[] { 0xFF, 0xFF, 0x00, 0x20, 0x00, 0x20, 0xEA, 0x00 }, "*uprostřed hlavičky*")]
    public void Parse_RejectsBrokenFiles(byte[] bytes, string message)
    {
        var parse = () => XexFile.Parse(bytes);

        parse.Should().Throw<InvalidDataException>().WithMessage(message);
    }

    [Fact]
    public void RealRythmizer_HasBootImageAndMoverSegments()
    {
        var xex = XexFile.Parse(RythmizerTestData.XexBytes);

        RythmizerTestData.XexBytes.Should().HaveCount(6333);
        xex.Segments.Select(segment => (segment.Start, segment.End)).Should().Equal((0x2A80, 0x42FF), (0x4300, 0x432A), (0x02E0, 0x02E1));
        xex.RunAddress.Should().Be(0x4300);
    }

    [Fact]
    public void BytePattern_MatchesWildcardsAndReportsMissingOrAmbiguousCode()
    {
        byte[] memory = [0xA9, 0x12, 0x85, 0xCC, 0xA9, 0x34, 0x85, 0xCC, 0xEA];
        var pattern = new BytePattern("A9 ?? 85 CC");

        pattern.FindAll(memory, 0, memory.Length).Should().Equal(0, 4);
        pattern.FindSingle(memory, 1, memory.Length, "test").Should().Be(4);

        var ambiguous = () => pattern.FindSingle(memory, 0, memory.Length, "ukazatel");
        ambiguous.Should().Throw<InvalidDataException>().WithMessage("*ukazatel víckrát*");
        var missing = () => new BytePattern("A9 ?? 85 CD").FindSingle(memory, 0, memory.Length, "ukazatel");
        missing.Should().Throw<InvalidDataException>().WithMessage("*chybí ukazatel*");
        BytePattern.Word(memory, 1).Should().Be(0x8512);
    }
}
