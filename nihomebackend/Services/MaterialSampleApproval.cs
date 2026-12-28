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
        answer.Result is MaterialSampleResult.Passed or MaterialSampleResult.PassedWithComments &&
        IsSameMaterial(line, answer);

    public static bool IsSameMaterial(MaterialSampleLineDetails line, MaterialSampleLineDetails other) =>
        Same(line.MaterialCode, other.MaterialCode) && Same(line.Name, other.Name) &&
        Same(line.Specification, other.Specification) && Same(line.Brand, other.Brand) && Same(line.Origin, other.Origin);

    /// <summary>Failed while any line still needs an approval; with comments when any approval carries one.</summary>
    public static MaterialSampleStatus Status(MaterialSample sample)
    {
        var latest = LatestAnswers(sample.Rounds);
        if (sample.Lines.Any(x => !IsPassed(x, latest))) return MaterialSampleStatus.Failed;
        return sample.Lines.Any(x => latest[x.LineNumber].Result == MaterialSampleResult.PassedWithComments)
            ? MaterialSampleStatus.PassedWithComments
            : MaterialSampleStatus.Passed;
    }

    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
