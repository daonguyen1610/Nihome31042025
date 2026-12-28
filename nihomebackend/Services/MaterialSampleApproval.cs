using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>Which material lines of a slip the owner or consultant has approved (spec 005 FR-043c and FR-043d).</summary>
public static class MaterialSampleApproval
{
    /// <summary>The latest recorded answer for each line number, across the rounds of one slip.</summary>
    public static Dictionary<int, MaterialSampleRoundLine> LatestAnswers(IEnumerable<MaterialSampleRound> rounds) =>
        rounds.OrderByDescending(x => x.Round).SelectMany(x => x.Lines)
            .Where(x => x.Result != null).DistinctBy(x => x.LineNumber).ToDictionary(x => x.LineNumber);

    /// <summary>
    /// The latest answer of the line passed and was given for this material. An edited code, name, specification,
    /// brand or origin is another material with no answer; a change of letter case is not.
    /// </summary>
    public static bool IsPassed(MaterialSampleLineDetails line, IReadOnlyDictionary<int, MaterialSampleRoundLine> latest) =>
        latest.TryGetValue(line.LineNumber, out var answer) &&
        IsApproval(answer.Result) && IsSameMaterial(line, answer);

    public static bool IsSameMaterial(MaterialSampleLineDetails line, MaterialSampleLineDetails other) =>
        Same(line.MaterialCode, other.MaterialCode) && Same(line.Name, other.Name) &&
        Same(line.Specification, other.Specification) && Same(line.Brand, other.Brand) && Same(line.Origin, other.Origin);

    /// <summary>
    /// Failed while any line still needs an approval; with comments when any approval carries one. Lines cannot
    /// change while a round is out, so the answers of a round just recorded apply to its lines as given.
    /// </summary>
    public static MaterialSampleStatus Status(MaterialSample sample, MaterialSampleRound? justAnswered = null)
    {
        var latest = LatestAnswers(sample.Rounds);
        var answered = justAnswered?.Lines.Select(x => x.LineNumber).ToHashSet() ?? [];
        if (sample.Lines.Any(x => answered.Contains(x.LineNumber)
                ? !IsApproval(latest[x.LineNumber].Result)
                : !IsPassed(x, latest)))
            return MaterialSampleStatus.Failed;
        return sample.Lines.Any(x => latest[x.LineNumber].Result == MaterialSampleResult.PassedWithComments)
            ? MaterialSampleStatus.PassedWithComments
            : MaterialSampleStatus.Passed;
    }

    private static bool IsApproval(MaterialSampleResult? result) =>
        result is MaterialSampleResult.Passed or MaterialSampleResult.PassedWithComments;

    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
