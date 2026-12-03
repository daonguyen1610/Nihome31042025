using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// KPI score arithmetic of PRD v2 section 6: an indicator meeting its target scores 100, scores
/// interpolate linearly and are clamped to the configured floor and cap; indicators without data
/// are left out and their weight is shared among the rest; the month total mixes the quantitative
/// and the manager part by the configured share.
/// </summary>
public static class KpiScoring
{
    /// <summary>
    /// The value scoring 0 for a lower-is-better indicator: the configured value, or twice the
    /// target when none is set. A target of 0 has no default, so the value must be configured.
    /// </summary>
    public static decimal? ZeroScoreValue(decimal target, decimal? configured) =>
        configured ?? (target > 0 ? target * 2 : null);

    /// <summary>
    /// Score of a raw value, or null when the indicator cannot be scored with this configuration
    /// (higher-is-better target not above 0, or no zero-score value above the target).
    /// </summary>
    public static decimal? Score(
        KpiTargetDirection direction,
        decimal raw,
        decimal target,
        decimal? zeroScoreValue,
        decimal floor,
        decimal cap)
    {
        decimal score;
        if (direction == KpiTargetDirection.HigherIsBetter)
        {
            if (target <= 0) return null;
            score = raw / target * 100m;
        }
        else
        {
            var zero = ZeroScoreValue(target, zeroScoreValue);
            if (zero is null || zero <= target) return null;
            score = (zero.Value - raw) / (zero.Value - target) * 100m;
        }
        return Math.Round(Math.Clamp(score, floor, cap), 4);
    }

    /// <summary>Weighted mean of the scored indicators, so missing ones give their weight to the rest.</summary>
    public static decimal? WeightedMean(IEnumerable<(decimal Weight, decimal Score)> items)
    {
        var list = items.Where(item => item.Weight > 0).ToList();
        var weight = list.Sum(item => item.Weight);
        if (weight <= 0) return null;
        return Math.Round(list.Sum(item => item.Weight * item.Score) / weight, 2);
    }

    /// <summary>
    /// Month total: <paramref name="quantitativeSharePercent"/> of the quantitative score plus
    /// the rest of the manager score. Null while a part with a non-zero share is missing.
    /// </summary>
    public static decimal? Total(int quantitativeSharePercent, decimal? quantitative, decimal? manager)
    {
        if (quantitativeSharePercent > 0 && quantitative is null) return null;
        if (quantitativeSharePercent < 100 && manager is null) return null;
        var share = quantitativeSharePercent / 100m;
        return Math.Round(share * (quantitative ?? 0m) + (1m - share) * (manager ?? 0m), 2);
    }
}
