using AtariDrumSynthDemo2AmigaMod.Atari;
using AtariDrumSynthDemo2AmigaMod.Conversion;

namespace AtariDrumSynthDemo2AmigaMod.Tests.Atari;

/// <summary>
///     Skutečný program Rythmizer AT1 (v2) z Resources a jeden běh jeho dema v emulátoru, sdílený všemi testy (v Debug
///     buildu trvá emulace celého dema kolem 17 s, v Release 2 s).
/// </summary>
internal static class RythmizerTestData
{
    public static readonly string XexPath = Path.Combine(AppContext.BaseDirectory, "Resources", "rythmizer-at1-v2.xex");

    private static readonly Lazy<byte[]> LazyBytes = new(() => File.ReadAllBytes(XexPath));

    private static readonly Lazy<DemoRender> LazyRender = new(() =>
        RythmizerDemoRenderer.Render(Image, Program, ConversionPipeline.AudioSampleRate));

    public static byte[] XexBytes => LazyBytes.Value;

    /// <summary>Nová kopie rozbalené paměti (testy ji smějí měnit).</summary>
    public static RythmizerImage Image => RythmizerUnpacker.Unpack(XexFile.Parse(XexBytes));

    public static RythmizerProgram Program => RythmizerAnalyzer.Analyze(Image);

    public static DemoRender Render => LazyRender.Value;
}
