using AtariDrumSynthDemo2AmigaMod.Atari;
using AtariDrumSynthDemo2AmigaMod.Audio;
using AtariDrumSynthDemo2AmigaMod.Conversion;
using AtariDrumSynthDemo2AmigaMod.Timeline;
using FluentAssertions;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Atari;

/// <summary>Celé demo v emulátoru (jeden sdílený běh, RythmizerTestData).</summary>
public sealed class RythmizerDemoRendererTests
{
    /// <summary>
    ///     O kolik se prodlouží průměrný krok, když obsluha VBI spotřebuje o 1 cyklus víc (změřeno 6. 12. 2026:
    ///     590 → 111,45712 ms, 593 → 111,47138 ms).
    /// </summary>
    private const double StepSecondsPerVbiCycle = 0.00475e-3;

    private static DemoRender Render => RythmizerTestData.Render;

    private static double AverageStepSeconds(IReadOnlyList<double> starts) =>
        LinearFit.Fit(Enumerable.Range(0, starts.Count).Select(k => (double) k).ToList(), starts.ToList()).Slope;

    /// <summary>
    ///     Kalibrace: s výchozí spotřebou VBI odpovídá průměrný krok dema atari800 na méně než polovinu vlivu jednoho
    ///     cyklu, takže <see cref="RythmizerDemoRenderer.DefaultVbiCycles" /> je nejbližší celé číslo.
    /// </summary>
    [Fact]
    public void DefaultVbiCycles_ReproduceTheAtari800StepLength()
    {
        var step = AverageStepSeconds(Render.StepStartSeconds);

        step.Should().BeApproximately(RythmizerDemoRenderer.ReferenceStepSeconds, StepSecondsPerVbiCycle / 2);
    }

    [Fact]
    public void Render_PlaysEveryStepOnceAfterTheKeyPress()
    {
        var starts = Render.StepStartSeconds;

        starts.Should().HaveCount(1246).And.BeInAscendingOrder();
        starts[0].Should().BeInRange(RythmizerDemoRenderer.KeyPressSeconds, RythmizerDemoRenderer.KeyPressSeconds + 0.03);
        var durations = starts.Zip(starts.Skip(1), (a, b) => b - a).ToList();
        durations.Should().OnlyContain(duration => duration > 0.105 && duration < 0.118, "krok trvá 9 × zpožďovací smyčka a kód nástroje");
        Render.EndSeconds.Should().BeGreaterThan(starts[^1] + 0.105);
        Render.UsedUnsupportedPokeyFeature.Should().BeFalse();
    }

    [Fact]
    public void Render_IsSilentBeforeTheDemoAndInRests()
    {
        var audio = new AudioSignal(Render.Audio.Select(value => (double) value).ToArray(), Render.SampleRate);
        var steps = RythmizerTestData.Program.DemoSteps;
        var starts = Render.StepStartSeconds;

        ConversionPipeline.IsSilent(audio, 0, starts[0] - 0.001).Should().BeTrue();
        for (var k = 0; k < steps.Count; k++)
        {
            var next = k + 1 < starts.Length ? starts[k + 1] : Render.EndSeconds;
            var silent = ConversionPipeline.IsSilent(audio, starts[k] + 0.001, next - starts[k] - 0.002);
            silent.Should().Be(steps[k] is null, $"krok {k} je {(steps[k] is null ? "pauza" : "nástroj")}");
        }
    }

    [Fact]
    public void Render_EndsWithSilenceAndHasPokeyLevels()
    {
        var audio = Render.Audio;
        var tail = (int) (RythmizerDemoRenderer.TrailingSilenceSeconds * Render.SampleRate);

        audio.Length.Should().Be((int) Math.Floor(Render.EndSeconds * Render.SampleRate) + tail);
        audio.TakeLast(tail).Should().OnlyContain(value => value == 0);
        audio.Max().Should().BeInRange(0.2f, 26 / 60f * 1.1f, "součet hlasitostí v demu nepřesáhne 26 z 60 (cvaknutí na začátku snare: $1F + $1B)");
    }
}
