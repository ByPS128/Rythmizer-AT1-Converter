using AtariDrumSynthDemo2AmigaMod.Video;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Video;

public sealed class RythmizerInstrumentTests
{
    [Fact]
    public void Values_AreRowsOfTheScreenInOrder()
    {
        var instruments = Enum.GetValues<RythmizerInstrument>();

        instruments.Select(instrument => (int) instrument).Should().Equal(Enumerable.Range(0, RythmizerScreen.InstrumentCount));

        // Názvy odpovídají řádkům obrazovky (HhClosed = „HH CLOSED“, Tom1 = „TOM 1“ …).
        instruments.Select(instrument => instrument.ToString().ToUpperInvariant())
            .Should().Equal(RythmizerScreen.RowNames.Take(RythmizerScreen.InstrumentCount).Select(name => name.Replace(" ", "")));
    }
}
