using System.Globalization;
using System.Text;

namespace StatFigure.Core.Charts.Forest;

/// <summary>What the forest plot should compare: one PARAMCD and the experimental vs reference treatment group.</summary>
/// <param name="ParamCode">Analysis parameter (PARAMCD) to compare.</param>
/// <param name="ExperimentalGroup">Group compared as the experimental arm; <see langword="null"/> picks the last group.</param>
/// <param name="ReferenceGroup">Group compared as the reference arm; <see langword="null"/> picks the first group.</param>
/// <param name="GroupVariable">
/// Optional column used to split the arms; <see langword="null"/> auto-detects the treatment variable (TRTP ...).
/// </param>
public sealed record ForestRequest(
    string ParamCode,
    string? ExperimentalGroup = null,
    string? ReferenceGroup = null,
    string? GroupVariable = null);

/// <summary>
/// One row of the forest plot table: either a subgroup dimension header, the overall row, or one subgroup stratum
/// with the two-arm event counts and the Peto hazard ratio with its 95% confidence interval.
/// </summary>
public sealed class ForestRow
{
    /// <summary>Row label ("总体", a dimension title for headers, or a subgroup category).</summary>
    public required string Label { get; init; }

    /// <summary>Dimension title this stratum belongs to; <see langword="null"/> for the overall row and headers.</summary>
    public string? Dimension { get; init; }

    /// <summary>True for a dimension header row (no statistics).</summary>
    public bool IsHeader { get; init; }

    /// <summary>True for the overall row across all analysis subjects.</summary>
    public bool IsOverall { get; init; }

    /// <summary>Events in the experimental group.</summary>
    public int ExperimentalEvents { get; init; }

    /// <summary>Subjects in the experimental group.</summary>
    public int ExperimentalTotal { get; init; }

    /// <summary>Events in the reference group.</summary>
    public int ReferenceEvents { get; init; }

    /// <summary>Subjects in the reference group.</summary>
    public int ReferenceTotal { get; init; }

    /// <summary>Peto one-step hazard ratio (experimental vs reference), or <see langword="null"/> when not estimable.</summary>
    public double? HazardRatio { get; init; }

    /// <summary>Lower bound of the 95% confidence interval of <see cref="HazardRatio"/>.</summary>
    public double? LowerLimit { get; init; }

    /// <summary>Upper bound of the 95% confidence interval of <see cref="HazardRatio"/>.</summary>
    public double? UpperLimit { get; init; }

    /// <summary>Log hazard ratio (O−E)/V used for the interaction test.</summary>
    public double? LogHazardRatio { get; init; }

    /// <summary>Standard error of <see cref="LogHazardRatio"/> (1/√V).</summary>
    public double? StandardError { get; init; }

    /// <summary>Two-sided log-rank p value for this stratum, when estimable.</summary>
    public double? LogRankP { get; init; }

    /// <summary>Interaction (heterogeneity) p value across the estimable strata of the same dimension.</summary>
    public double? InteractionP { get; init; }

    /// <summary>Total events across both groups.</summary>
    public int Events => ExperimentalEvents + ReferenceEvents;

    /// <summary>Total subjects across both groups.</summary>
    public int Total => ExperimentalTotal + ReferenceTotal;

    /// <summary>True when the hazard ratio and both confidence limits are finite.</summary>
    public bool IsEstimable => HazardRatio is not null && LowerLimit is not null && UpperLimit is not null;

    /// <summary>Inverse-variance weight V = 1/SE² (0 when not estimable).</summary>
    public double Weight => StandardError is > 0d ? 1d / (StandardError.Value * StandardError.Value) : 0d;
}

/// <summary>One subgroup dimension: header title, strata in display order and the interaction test across strata.</summary>
public sealed class ForestDimension
{
    /// <summary>Dimension title, for example "年龄".</summary>
    public required string Title { get; init; }

    /// <summary>Subgroup strata in display order.</summary>
    public required IReadOnlyList<ForestRow> Strata { get; init; }

    /// <summary>Chi-square statistic of the heterogeneity (interaction) test, or <see langword="null"/> when fewer than two strata are estimable.</summary>
    public double? InteractionChiSquare { get; init; }

    /// <summary>Interaction p value (degrees of freedom = estimable strata − 1), or <see langword="null"/> when not computable.</summary>
    public double? InteractionP { get; init; }

    /// <summary>Number of strata with an estimable hazard ratio.</summary>
    public int EstimableStratumCount
    {
        get
        {
            var count = 0;
            foreach (var stratum in Strata)
            {
                if (stratum.IsEstimable)
                {
                    count++;
                }
            }

            return count;
        }
    }
}

/// <summary>Everything the forest chart control needs to draw one two-arm comparison of an ADTTE parameter.</summary>
public sealed class ForestPlotData
{
    /// <summary>ADTTE member name.</summary>
    public required string DatasetName { get; init; }

    /// <summary>PARAMCD value, for example OS.</summary>
    public required string ParameterCode { get; init; }

    /// <summary>PARAM text, for example "Overall Survival (months)".</summary>
    public required string ParameterName { get; init; }

    /// <summary>Variable the treatment groups came from (TRTP, TRTA, ARM ...).</summary>
    public required string GroupVariable { get; init; }

    /// <summary>All treatment groups present for the parameter, in display order.</summary>
    public required IReadOnlyList<string> Groups { get; init; }

    /// <summary>Experimental treatment group (numerator of the hazard ratio).</summary>
    public required string ExperimentalGroup { get; init; }

    /// <summary>Reference treatment group (denominator of the hazard ratio).</summary>
    public required string ReferenceGroup { get; init; }

    /// <summary>Overall comparison across all experimental and reference subjects.</summary>
    public required ForestRow Overall { get; init; }

    /// <summary>Subgroup dimensions with at least two non-empty categories, in display order.</summary>
    public required IReadOnlyList<ForestDimension> Dimensions { get; init; }

    /// <summary>Dataset that supplied the subgroup variables (normally ADSL), or <see langword="null"/> when subgroups came from the ADTTE table itself.</summary>
    public string? SubgroupDatasetName { get; init; }

    /// <summary>Subjects with parameter records that lacked a usable time or censoring value.</summary>
    public int ExcludedCount { get; init; }

    /// <summary>Flat row list for rendering: the overall row, then a header and the strata for each dimension.</summary>
    public IReadOnlyList<ForestRow> Rows
    {
        get
        {
            var rows = new List<ForestRow> { Overall };
            foreach (var dimension in Dimensions)
            {
                rows.Add(new ForestRow { Label = dimension.Title, IsHeader = true });
                rows.AddRange(dimension.Strata);
            }

            return rows;
        }
    }

    public bool HasSubgroups => Dimensions.Count > 0;

    public int DimensionCount => Dimensions.Count;

    public int StratumCount
    {
        get
        {
            var count = 0;
            foreach (var dimension in Dimensions)
            {
                count += dimension.Strata.Count;
            }

            return count;
        }
    }

    public int TotalSubjects => Overall.Total;

    public int TotalEvents => Overall.Events;

    public int ExperimentalSubjects => Overall.ExperimentalTotal;

    public int ReferenceSubjects => Overall.ReferenceTotal;

    public string ComparisonLabel => $"{ExperimentalGroup} vs {ReferenceGroup}";

    /// <summary>Smallest lower confidence limit across all estimable rows, or <see langword="null"/> when nothing is estimable.</summary>
    public double? MinLowerLimit => ExtremumLimit(findMax: false);

    /// <summary>Largest upper confidence limit across all estimable rows, or <see langword="null"/> when nothing is estimable.</summary>
    public double? MaxUpperLimit => ExtremumLimit(findMax: true);

    /// <summary>Number of dimensions whose interaction test is computable.</summary>
    public int TestedDimensionCount
    {
        get
        {
            var count = 0;
            foreach (var dimension in Dimensions)
            {
                if (dimension.InteractionP is not null)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>Formats a ratio with two decimals, for example "0.93".</summary>
    public static string FormatRatio(double value)
    {
        var rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        if (rounded == 0d)
        {
            rounded = 0d;
        }

        return rounded.ToString("0.00", CultureInfo.InvariantCulture);
    }

    /// <summary>Formats a confidence interval as "lower–upper", for example "0.13–6.88".</summary>
    public static string FormatCi(ForestRow row)
        => row.IsEstimable ? $"{FormatRatio(row.LowerLimit!.Value)}–{FormatRatio(row.UpperLimit!.Value)}" : NotEstimable;

    /// <summary>Formats the estimate with its 95% confidence interval, for example "0.93 (0.13–6.88)" or "NE".</summary>
    public static string FormatHazardRatioCi(ForestRow row)
        => row.IsEstimable ? $"{FormatRatio(row.HazardRatio!.Value)} ({FormatCi(row)})" : NotEstimable;

    /// <summary>Formats the event / subject count pair, for example "2/3".</summary>
    public static string FormatEvents(int events, int total) => $"{events}/{total}";

    /// <summary>Formats a p value with three decimals, showing "&lt;0.001" for very small values and "—" when absent.</summary>
    public static string FormatP(double? p)
    {
        if (p is null || !double.IsFinite(p.Value))
        {
            return "—";
        }

        var value = Math.Clamp(p.Value, 0d, 1d);
        if (value < 0.001d)
        {
            return "<0.001";
        }

        return value >= 0.9995d ? "1.000" : value.ToString("0.000", CultureInfo.InvariantCulture);
    }

    /// <summary>Label shown when a hazard ratio cannot be estimated for a row.</summary>
    public const string NotEstimable = "NE";

    /// <summary>Short summary of the comparison for subtitles and export captions.</summary>
    public string SummaryText
    {
        get
        {
            var builder = new StringBuilder();
            builder.Append(ComparisonLabel);
            builder.Append(" · ");
            builder.Append(FormatHazardRatioCi(Overall));
            return builder.ToString();
        }
    }

    private double? ExtremumLimit(bool findMax)
    {
        double? result = null;
        foreach (var row in Rows)
        {
            if (row.IsHeader || !row.IsEstimable)
            {
                continue;
            }

            var value = findMax ? row.UpperLimit!.Value : row.LowerLimit!.Value;
            if (result is null)
            {
                result = value;
            }
            else
            {
                result = findMax ? Math.Max(result.Value, value) : Math.Min(result.Value, value);
            }
        }

        return result;
    }
}

/// <summary>Outcome of a <c>ForestBuilder.Build</c> call: either data or a user-facing error message.</summary>
public sealed class ForestBuildResult
{
    private ForestBuildResult(ForestPlotData? data, string? error)
    {
        Data = data;
        Error = error;
    }

    public ForestPlotData? Data { get; }

    public string? Error { get; }

    public bool IsSuccess => Data is not null;

    internal static ForestBuildResult Success(ForestPlotData data) => new(data, null);

    internal static ForestBuildResult Failure(string error) => new(null, error);
}
