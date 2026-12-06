using System.Globalization;
using System.Text;
using AtariDrumSynthDemo2AmigaMod.Timeline;
using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Output;

/// <summary>Řádek osy kroků načtený z CSV (pro ověření MODu).</summary>
internal sealed record TimelineRow(int Step, double TimeSeconds, int? Instrument, double? OnsetSeconds);

/// <summary>
///     Osa kroků jako CSV (oddělovač čárka, desetinná tečka): co hraje v kterém kroku, odkud se to ví a kdy úder
///     začíná ve zvuku videa. Čte ji ověřovací nástroj.
/// </summary>
internal static class TimelineCsv
{
    private const string Header = "step,time_s,instrument,instrument_name,source,marker,audio_class,audio_margin,onset_s,duration_ms";

    public static void Write(string path, IReadOnlyList<StepDecision> steps, int sampleRate)
    {
        var text = new StringBuilder();
        text.AppendLine(Header);
        foreach (var step in steps)
        {
            var columns = new[]
            {
                step.Step.ToString(CultureInfo.InvariantCulture),
                step.TimeSeconds.ToString("F6", CultureInfo.InvariantCulture),
                step.Instrument?.ToString(CultureInfo.InvariantCulture) ?? "",
                step.Instrument is { } instrument ? RythmizerScreen.RowNames[instrument] : "",
                step.Source.ToString(),
                step.MarkerRow is { } row ? RythmizerScreen.RowNames[row] : "",
                step.AudioClass is { } audio ? RythmizerScreen.RowNames[audio.Instrument] : "",
                step.AudioClass?.Margin.ToString("F3", CultureInfo.InvariantCulture) ?? "",
                step.Hit is { } hit ? (hit.OnsetIndex / (double) sampleRate).ToString("F6", CultureInfo.InvariantCulture) : "",
                step.Hit is { } h ? (h.Length * 1000.0 / sampleRate).ToString("F1", CultureInfo.InvariantCulture) : ""
            };
            text.AppendLine(string.Join(',', columns));
        }

        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
    }

    public static IReadOnlyList<TimelineRow> Read(string path)
    {
        var lines = File.ReadAllLines(path);
        if (lines.Length == 0 || lines[0] != Header)
        {
            throw new InvalidDataException($"'{path}' není osa kroků (čekám hlavičku '{Header}').");
        }

        var rows = new List<TimelineRow>();
        for (var i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
            {
                continue;
            }

            var columns = lines[i].Split(',');
            if (columns.Length != 10)
            {
                throw new InvalidDataException($"'{path}', řádek {i + 1}: čekám 10 sloupců, je jich {columns.Length}.");
            }

            rows.Add(new TimelineRow(
                int.Parse(columns[0], CultureInfo.InvariantCulture),
                double.Parse(columns[1], CultureInfo.InvariantCulture),
                columns[2].Length == 0 ? null : int.Parse(columns[2], CultureInfo.InvariantCulture),
                columns[8].Length == 0 ? null : double.Parse(columns[8], CultureInfo.InvariantCulture)));
        }

        return rows;
    }
}
