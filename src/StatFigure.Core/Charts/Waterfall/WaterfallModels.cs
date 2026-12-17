using System.Globalization;
using StatFigure.Core.Charts.PoolPlot;

namespace StatFigure.Core.Charts.Waterfall;

/// <summary>What the waterfall plot should show.</summary>
/// <param name="ParamCode">Analysis parameter (PARAMCD) to plot.</param>
/// <param name="GroupVariable">
/// Optional column used to group the subjects; <see langword="null"/> auto-detects the treatment variable (TRTP ...).
/// </param>
public sealed record WaterfallRequest(string ParamCode, string? GroupVariable = null);

/// <summary>RECIST 1.1 percent-change thresholds drawn as reference lines on the waterfall plot.</summary>
public static class WaterfallThresholds
{
    /// <summary>At or below -30% change a tumour assessment qualifies as a partial response.</summary>
    public const double PartialResponsePercent = -30d;

    /// <summary>At or above +20% change a tumour assessment qualifies as progressive disease.</summary>
    public const double ProgressiveDiseasePercent = 20d;
}

/// <summary>One subject bar of the waterfall plot: the subject's best (deepest) percent change from baseline.</summary>
public sealed class WaterfallSubject
{
    /// <summary>Short subject identifier (SUBJID when available, otherwise USUBJID).</summary>
    public required string SubjectId { get; init; }

    /// <summary>Unique subject identifier (USUBJID).</summary>
    public required string UniqueId { get; init; }

    /// <summary>Treatment group label (TRTP / TRTA / ARM ...).</summary>
    public required string Group { get; init; }

    /// <summary>Index of the treatment group for palette lookups.</summary>
    public required int GroupIndex { get; init; }

    /// <summary>Best percent change from baseline (the smallest PCHG across post-baseline assessments).</summary>
    public required double PercentChange { get; init; }

    /// <summary>Baseline tumour measurement (BASE).</summary>
    public required double Baseline { get; init; }

    /// <summary>Tumour measurement at the visit that produced <see cref="PercentChange"/> (AVAL).</summary>
    public required double BestValue { get; init; }

    /// <summary>Absolute change at the best visit (CHG).</summary>
    public required double Change { get; init; }

    /// <summary>Best overall response category that seeds the bar colour.</summary>
    public required ResponseCategory Category { get; init; }

    /// <summary>True when <see cref="Category"/> came from the paired ADRS BESTRESP records; false when derived from RECIST thresholds.</summary>
    public required bool CategoryFromResponse { get; init; }

    /// <summary>Visit of the best assessment (VISIT), when present.</summary>
    public string? Visit { get; init; }

    /// <summary>Date of the best assessment (ADT), formatted when present.</summary>
    public string? Date { get; init; }

    /// <summary>Study day of the best assessment (ADY), when present.</summary>
    public double? StudyDay { get; init; }

    /// <summary>Number of usable post-baseline assessments for the subject.</summary>
    public int AssessmentCount { get; init; }

    /// <summary>Short code of <see cref="Category"/>, for example PR.</summary>
    public string ResponseCode => ResponseCategories.Code(Category);

    /// <summary>Chinese label of <see cref="Category"/>.</summary>
    public string ResponseLabel => ResponseCategories.Label(Category);
}

/// <summary>Everything the waterfall chart control needs to draw one parameter of an ADTR dataset.</summary>
public sealed class WaterfallPlotData
{
    /// <summary>ADTR member name.</summary>
    public required string DatasetName { get; init; }

    /// <summary>PARAMCD value, for example SUMDIAM.</summary>
    public required string ParameterCode { get; init; }

    /// <summary>PARAM text, for example "Sum of Diameter (mm)".</summary>
    public required string ParameterName { get; init; }

    /// <summary>Display unit derived from PARAM, for example mm.</summary>
    public required string ValueUnit { get; init; }

    /// <summary>Variable the treatment groups came from (TRTP, TRTA, ARM ...).</summary>
    public required string GroupVariable { get; init; }

    /// <summary>Subjects sorted by best percent change, largest increase first (left to right).</summary>
    public required IReadOnlyList<WaterfallSubject> Subjects { get; init; }

    /// <summary>Subjects with parameter records but no usable post-baseline percent change.</summary>
    public required int ExcludedCount { get; init; }

    /// <summary>Median of the plotted best percent changes.</summary>
    public required double MedianPercentChange { get; init; }

    /// <summary>Dataset that supplied the best overall response categories (ADRS), or <see langword="null"/> when none matched.</summary>
    public string? ResponseDatasetName { get; init; }

    /// <summary>PARAMCD of the response records used for the bar colours.</summary>
    public string ResponseParameterCode { get; init; } = "BESTRESP";

    /// <summary>Number of subjects whose response category came from <see cref="ResponseDatasetName"/>.</summary>
    public int ResponseMatchedCount { get; init; }

    /// <summary>Number of subjects whose response category was derived from RECIST thresholds.</summary>
    public int ResponseDerivedCount { get; init; }

    /// <summary>True when at least one subject's response category came from the paired response dataset.</summary>
    public bool HasResponseMapping => ResponseMatchedCount > 0;

    /// <summary>Largest (most positive) best percent change among plotted subjects.</summary>
    public double MaxPercentChange => Subjects.Count > 0 ? Subjects[0].PercentChange : 0d;

    /// <summary>Smallest (most negative) best percent change among plotted subjects.</summary>
    public double MinPercentChange => Subjects.Count > 0 ? Subjects[^1].PercentChange : 0d;

    /// <summary>Number of plotted subjects in one response category.</summary>
    public int CountCategory(ResponseCategory category)
    {
        var count = 0;
        foreach (var subject in Subjects)
        {
            if (subject.Category == category)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Formats a percent change with a sign and two decimals, for example "+48.70%" or "-56.69%".</summary>
    public static string FormatPercent(double value)
    {
        var rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        if (rounded == 0d)
        {
            rounded = 0d;
        }

        var text = rounded.ToString("0.00", CultureInfo.InvariantCulture);
        return rounded > 0d ? $"+{text}%" : $"{text}%";
    }

    /// <summary>Formats a percent change for compact bar labels, for example "+48.7%" or "-56.7%".</summary>
    public static string FormatPercentCompact(double value)
    {
        var rounded = Math.Round(value, 1, MidpointRounding.AwayFromZero);
        if (rounded == 0d)
        {
            rounded = 0d;
        }

        var text = rounded.ToString("0.0", CultureInfo.InvariantCulture);
        return rounded > 0d ? $"+{text}%" : $"{text}%";
    }

    /// <summary>Formats an axis tick percentage, for example "-30%" or "0%".</summary>
    public static string FormatTickPercent(double value)
    {
        var rounded = Math.Round(value, 1);
        if (rounded == 0d)
        {
            return "0%";
        }

        return $"{rounded.ToString("0.#", CultureInfo.InvariantCulture)}%";
    }

    /// <summary>Formats a measurement without a unit, for example "15.7".</summary>
    public static string FormatNumber(double value)
    {
        var rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        if (rounded == 0d)
        {
            rounded = 0d;
        }

        return rounded.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>Formats a signed measurement without a unit, for example "+7.5" or "-8.9".</summary>
    public static string FormatSignedNumber(double value)
    {
        var rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        if (rounded == 0d)
        {
            rounded = 0d;
        }

        var text = rounded.ToString("0.##", CultureInfo.InvariantCulture);
        return rounded > 0d ? $"+{text}" : text;
    }

    /// <summary>Formats a measurement with the parameter unit, for example "15.7 mm".</summary>
    public string FormatValueWithUnit(double value, bool signed = false)
    {
        var text = signed ? FormatSignedNumber(value) : FormatNumber(value);
        return string.IsNullOrEmpty(ValueUnit) ? text : $"{text} {ValueUnit}";
    }
}

/// <summary>Outcome of a <c>WaterfallBuilder.Build</c> call: either data or a user-facing error message.</summary>
public sealed class WaterfallBuildResult
{
    private WaterfallBuildResult(WaterfallPlotData? data, string? error)
    {
        Data = data;
        Error = error;
    }

    public WaterfallPlotData? Data { get; }

    public string? Error { get; }

    public bool IsSuccess => Data is not null;

    internal static WaterfallBuildResult Success(WaterfallPlotData data) => new(data, null);

    internal static WaterfallBuildResult Failure(string error) => new(null, error);
}
