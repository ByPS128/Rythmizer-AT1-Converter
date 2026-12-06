using AtariDrumSynthDemo2AmigaMod.Audio;
using AtariDrumSynthDemo2AmigaMod.Classification;
using AtariDrumSynthDemo2AmigaMod.Video;

namespace AtariDrumSynthDemo2AmigaMod.Timeline;

internal enum DecisionSource
{
    /// <summary>Spolehlivá značka ve videu (nově rozsvícená během kroku).</summary>
    Marker,

    /// <summary>Značku video nezachytilo, nástroj určil zvuk.</summary>
    Audio,

    /// <summary>V kroku nic nehraje.</summary>
    Silence,

    /// <summary>Nástroj z dat dema v programu Rythmizer (vstup XEX).</summary>
    Program
}

/// <summary>Konečné rozhodnutí za jeden krok.</summary>
/// <param name="Instrument">Index nástroje 0–8, nebo null pro ticho.</param>
/// <param name="AudioClass">Co v kroku slyší klasifikátor (pro kontrolu i u kroků rozhodnutých značkou).</param>
internal sealed record StepDecision(
    int Step,
    double TimeSeconds,
    int? Instrument,
    DecisionSource Source,
    int? MarkerRow,
    AudioClassification? AudioClass,
    Hit? Hit);

internal sealed record DecisionResult(IReadOnlyList<StepDecision> Steps, IReadOnlyList<string> Warnings);

/// <summary>
///     Spojí značky z videa se zvukem. Značka je spolehlivá, když se v kroku nově rozsvítí (VideoStepTimeline),
///     protože ji Rythmizer kreslí sám podle hraného nástroje. Krátké zvuky (BD, HH, WB) ale rozsvítí značku na méně
///     než dva snímky Atari a video, které ukládá každý druhý, je mine: tam rozhoduje klasifikace zvuku natrénovaná
///     na krocích se spolehlivou značkou.
/// </summary>
internal static class StepDecider
{
    public static DecisionResult Decide(VideoTimeline video, StepGrid grid, HitAnalyzer analyzer)
    {
        var warnings = new List<string>();
        var hits = new Dictionary<int, Hit>();
        foreach (var step in video.Steps)
        {
            if (analyzer.Analyze(step.Number, grid.StepTime(step.Number)) is { } hit)
            {
                hits[step.Number] = hit;
            }
        }

        var training = video.Steps
            .Where(step => step.MarkerRow is { } row && row < RythmizerScreen.InstrumentCount && hits.ContainsKey(step.Number))
            .Select(step => (hits[step.Number].Features, step.MarkerRow!.Value))
            .ToList();
        if (training.Count == 0)
        {
            throw new InvalidDataException("Ve videu není žádný krok se spolehlivou značkou a zvukem, klasifikátor nemá z čeho se učit.");
        }

        var classifier = InstrumentClassifier.Train(training);
        var missingClasses = Enumerable.Range(0, RythmizerScreen.InstrumentCount).Except(classifier.Classes).ToList();
        if (missingClasses.Count > 0)
        {
            warnings.Add($"Nástroje bez spolehlivé značky (klasifikátor je nepozná): {string.Join(", ", missingClasses.Select(i => RythmizerScreen.RowNames[i]))}.");
        }

        var decisions = new List<StepDecision>();
        foreach (var step in video.Steps)
        {
            hits.TryGetValue(step.Number, out var hit);
            var audioClass = hit is null ? null : classifier.Classify(hit.Features);
            var time = grid.StepTime(step.Number);
            var markerRow = step.MarkerRow;
            StepDecision decision;
            if (markerRow == RythmizerScreen.SkipRow)
            {
                decision = new StepDecision(step.Number, time, null, DecisionSource.Marker, markerRow, audioClass, hit);
                if (hit is not null)
                {
                    warnings.Add($"Krok {step.Number}: značka SKIP A BEAT, ale zvuk hraje; nechávám ticho podle značky.");
                }
            }
            else if (markerRow is { } row)
            {
                decision = new StepDecision(step.Number, time, row, DecisionSource.Marker, row, audioClass, hit);
                if (hit is null)
                {
                    warnings.Add($"Krok {step.Number}: značka {RythmizerScreen.RowNames[row]}, ale ve zvuku je ticho.");
                }
            }
            else if (audioClass is not null)
            {
                decision = new StepDecision(step.Number, time, audioClass.Instrument, DecisionSource.Audio, null, audioClass, hit);
            }
            else
            {
                decision = new StepDecision(step.Number, time, null, DecisionSource.Silence, null, null, null);
            }

            decisions.Add(decision);
        }

        return new DecisionResult(decisions, warnings.Concat(video.Warnings).ToList());
    }
}
