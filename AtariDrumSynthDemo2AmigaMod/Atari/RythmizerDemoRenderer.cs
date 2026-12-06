namespace AtariDrumSynthDemo2AmigaMod.Atari;

/// <summary>Výsledek běhu dema v emulátoru.</summary>
/// <param name="Audio">Výstup POKEY (unipolární, bez horní propusti) od zapnutí programu.</param>
/// <param name="StepStartSeconds">Kdy PLAY smyčka přečetla krok 0 … N−1 (začátek kroku = začátek zvuku).</param>
/// <param name="EndSeconds">Kdy smyčka po posledním kroku přečetla ukončovací bajt.</param>
internal sealed record DemoRender(float[] Audio, int SampleRate, double[] StepStartSeconds, double EndSeconds, bool UsedUnsupportedPokeyFeature);

/// <summary>
///     Spustí Rythmizer od jeho startu, ve smyčce čekání na klávesu „stiskne“ D (zápis kódu do CH $02FC, jako to dělá
///     obsluha klávesnice v OS) a nechá demo jednou celé přehrát.
/// </summary>
internal static class RythmizerDemoRenderer
{
    /// <summary>
    ///     Obsluha VBI v OS spotřebuje za snímek tolik cyklů CPU. Kalibrováno 6. 12. 2026 na průměrnou délku kroku dema
    ///     v emulátoru atari800 (PAL 800XL, Altirra OS) 111,467 ms; hodnota pohltí i drobné odchylky modelu DMA
    ///     (AnticTiming). Postup a ověření proti videu: docs/plans/xex-input.md.
    /// </summary>
    public const int DefaultVbiCycles = 592;

    /// <summary>Průměrná délka kroku dema v atari800, na kterou je <see cref="DefaultVbiCycles" /> kalibrované.</summary>
    public const double ReferenceStepSeconds = 0.11146699;

    public const double TrailingSilenceSeconds = 0.3;

    /// <summary>Kdy (od startu programu) se „stiskne“ D.</summary>
    public const double KeyPressSeconds = 0.5;

    /// <summary>OS po startu nastaví SDMCTL = $22 (normální šířka, DMA display listu); Rythmizer ji nemění.</summary>
    public const int OsDefaultDmaControl = 0x22;

    public static DemoRender Render(RythmizerImage image, RythmizerProgram program, int sampleRate, int vbiCycles = DefaultVbiCycles)
    {
        var memory = (byte[]) image.Memory.Clone();
        var free = AnticTiming.FreeCyclesPerLine(memory, program.DisplayListAddress, OsDefaultDmaControl);
        var machine = new AtariMachine(memory, free, vbiCycles, sampleRate);
        machine.Cpu.PC = program.EntryAddress;
        machine.Cpu.S = 0xFF;

        // Start programu: inicializace a čekání na klávesu v režimu RECORD.
        var guard = 0L;
        while (machine.Cpu.PC != program.KeyWaitAddress)
        {
            machine.Step();
            if (++guard > 10_000_000)
            {
                throw new InvalidOperationException("Program se po startu nedostal do čekání na klávesu.");
            }
        }

        // Klávesa přijde až po chvíli čekání: před prvním úderem je ticho, ze kterého rozbor úderů pozná jeho začátek.
        var pressAt = (long) (KeyPressSeconds * Pokey.ClockHz);
        while (machine.CurrentCycle < pressAt || machine.Cpu.PC != program.KeyWaitAddress)
        {
            machine.Step();
        }

        memory[RythmizerAnalyzer.KeyCodeAddress] = (byte) program.DemoKeyCode;

        var starts = new List<double>();
        var stepCount = program.DemoSteps.Count;
        var limit = (long) ((stepCount + 10) * 0.5 * Pokey.ClockHz);
        while (true)
        {
            if (machine.Cpu.PC == program.PlayFetchAddress)
            {
                if (starts.Count == stepCount)
                {
                    break;
                }

                starts.Add(machine.CurrentSeconds);
            }

            machine.Step();
            if (machine.CurrentCycle > limit)
            {
                throw new InvalidOperationException($"Demo neskončilo ani po {limit / Pokey.ClockHz:F0} s emulace (přehráno {starts.Count} kroků).");
            }
        }

        // Každý zvuk dozní uvnitř svého kroku, takže v okamžiku ukončovacího bajtu je ticho. Demo by pak hrálo znovu
        // od začátku; místo toho se za konec doplní ticho (pro okna rozboru posledního úderu).
        var end = machine.CurrentSeconds;
        machine.FlushAudio();
        var played = machine.Pokey.Output(Math.Min(machine.Pokey.AvailableSamples, (int) Math.Floor(end * sampleRate)));
        var audio = played.Concat(new float[(int) (TrailingSilenceSeconds * sampleRate)]).ToArray();
        return new DemoRender(audio, sampleRate, starts.ToArray(), end, machine.Pokey.UsedUnsupportedFeature);
    }
}
