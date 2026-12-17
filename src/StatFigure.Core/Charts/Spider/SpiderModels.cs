using System.Globalization;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Waterfall;

namespace StatFigure.Core.Charts.Spider;

/// <summary>What the spider plot should show: one PARAMCD and an optional treatment-group filter.</summary>
/// <param name="ParamCode">Analysis parameter (PARAMCD) to plot.</param>
/// <param name="TreatmentGroup">Optional value of the grouping variable to keep; <see langword="null"/> keeps all groups.</param>
/// <param name="GroupVariable">
/// Optional column used to group the subjects; <see langword="null"/> auto-detects the treatment variable (TRTP ...).
/// </param>
public sealed record SpiderRequest(string ParamCode, string? TreatmentGroup = null, string? GroupVariable = null);

/// <summary>One assessment on a subject's tumour-load trajectory; the baseline is kept as a point at day 0.</summary>
public sealed class SpiderVisitPoint
{
    /// <summary>Visit label (AVISIT or VISIT), for example "Tumor Assessment W8"; "基线" for the baseline point.</summary>
    public required string Visit { get; init; }

    /// <summary>Days relative to treatment start (ADY); the baseline point is placed at day 0.</summary>
    public required double TimeDays { get; init; }

    /// <summary>Percent change from baseline at this assessment (PCHG or derived from CHG / BASE).</summary>
    public required double PercentChange { get; init; }

    /// <summary>Tumour measurement at this assessment (AVAL).</summary>
    public required double Value { get; init; }

    /// <summary>Baseline tumour measurement (BASE).</summary>
    public required double Baseline { get; init; }

    /// <summary>Absolute change from baseline at this assessment (CHG).</summary>
    public required double Change { get; init; }

    /// <summary>Assessment date (ADT), formatted when present.</summary>
    public string? Date { get; init; }

    /// <summary>Raw study day of the assessment (ADY), when present; <see langword="null"/> for the baseline point.</summary>
    public double? StudyDay { get; init; }

    /// <summary>True for the synthetic baseline point at day 0 with 0% change.</summary>
    public bool IsBaseline { get; init; }
}

/// <summary>One subject's longitudinal percent-change trajectory plus best overall response metadata.</summary>
public sealed class SpiderSubject
{
    /// <summary>Short subject identifier (SUBJID when available, otherwise USUBJID).</summary>
    public required string SubjectId { get; init; }

    /// <summary>Unique subject identifier (USUBJID).</summary>
    public required string UniqueId { get; init; }

    /// <summary>Treatment group label (TRTP / TRTA / ARM ...).</summary>
    public required string Group { get; init; }

    /// <summary>Index of the treatment group for palette lookups.</summary>
    public required int GroupIndex { get; init; }

    /// <summary>Baseline point at day 0 followed by post-baseline assessments in ascending time order.</summary>
    public required IReadOnlyList<SpiderVisitPoint> Points { get; init; }

    /// <summary>Best overall response category that seeds the line colour.</summary>
    public required ResponseCategory Category { get; init; }

    /// <summary>True when <see cref="Category"/> came from the paired ADRS BESTRESP records; false when derived from RECIST thresholds.</summary>
    public required bool CategoryFromResponse { get; init; }

    /// <summary>Baseline tumour measurement (BASE).</summary>
    public required double Baseline { get; init; }

    /// <summary>Best (smallest) post-baseline percent change across the trajectory.</summary>
    public required double BestPercentChange { get; init; }

    /// <summary>Visit label of the best assessment.</summary>
    public required string BestVisit { get; init; }

    /// <summary>Study day of the best assessment.</summary>
    public required double BestTimeDays { get; init; }

    /// <summary>Number of usable post-baseline assessments for the subject.</summary>
    public required int AssessmentCount { get; init; }

    /// <summary>Short code of <see cref="Category"/>, for example PR.</summary>
    public string ResponseCode => ResponseCategories.Code(Category);

    /// <summary>Chinese label of <see cref="Category"/>.</summary>
    public string ResponseLabel => ResponseCategories.Label(Category);
}

/// <summary>Everything the spider chart control needs to draw one parameter of an ADTR dataset.</summary>
public sealed class SpiderPlotData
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

    /// <summary>Plotted subjects ordered by treatment group then subject identifier.</summary>
    public required IReadOnlyList<SpiderSubject> Subjects { get; init; }

    /// <summary>All treatment groups present for the parameter, in display order.</summary>
    public required IReadOnlyList<string> Groups { get; init; }

    /// <summary>Treatment group the subjects were filtered to, or <see langword="null"/> when all groups are shown.</summary>
    public string? GroupFilter { get; init; }

    /// <summary>Evaluable subjects across all treatment groups before <see cref="GroupFilter"/> is applied.</summary>
    public required int TotalSubjectCount { get; init; }

    /// <summary>Subjects with parameter records but no usable post-baseline trajectory.</summary>
    public required int ExcludedCount { get; init; }

    /// <summary>Median of the plotted subjects' best percent changes.</summary>
    public required double MedianBestPercentChange { get; init; }

    /// <summary>Dataset that supplied the best overall response categories (ADRS), or <see langword="null"/> when none matched.</summary>
    public string? ResponseDatasetName { get; init; }

    /// <summary>PARAMCD of the response records used for the line colours.</summary>
    public string ResponseParameterCode { get; init; } = "BESTRESP";

    /// <summary>Number of plotted subjects whose response category came from <see cref="ResponseDatasetName"/>.</summary>
    public int ResponseMatchedCount { get; init; }

    /// <summary>Number of plotted subjects whose response category was derived from RECIST thresholds.</summary>
    public int ResponseDerivedCount { get; init; }

    /// <summary>True when at least one plotted subject's response category came from the paired response dataset.</summary>
    public bool HasResponseMapping => ResponseMatchedCount > 0;

    /// <summary>True when the data only contains subjects of one filtered treatment group.</summary>
    public bool IsFiltered => !string.IsNullOrEmpty(GroupFilter);

    /// <summary>Largest time coordinate across all plotted points (inclusive of the baseline at day 0).</summary>
    public double MaxTimeDays => ExtremumTime(findMax: true);

    /// <summary>Smallest time coordinate across all plotted points (normally 0 from the baseline point).</summary>
    public double MinTimeDays => ExtremumTime(findMax: false);

    /// <summary>Largest (most positive) percent change across all plotted assessments, including baseline 0%.</summary>
    public double MaxPercentChange => ExtremumPercent(findMax: true);

    /// <summary>Smallest (most negative) percent change across all plotted assessments, including baseline 0%.</summary>
    public double MinPercentChange => ExtremumPercent(findMax: false);

    /// <summary>Largest best percent change among plotted subjects.</summary>
    public double MaxBestPercentChange => Subjects.Count == 0 ? 0d : Subjects.Max(s => s.BestPercentChange);

    /// <summary>Smallest best percent change among plotted subjects.</summary>
    public double MinBestPercentChange => Subjects.Count == 0 ? 0d : Subjects.Min(s => s.BestPercentChange);

    /// <summary>Total number of post-baseline assessments across plotted subjects.</summary>
    public int AssessmentCount
    {
        get
        {
            var total = 0;
            foreach (var subject in Subjects)
            {
                total += subject.AssessmentCount;
            }

            return total;
        }
    }

    /// <summary>Smallest number of post-baseline assessments per plotted subject.</summary>
    public int MinAssessments => Subjects.Count == 0 ? 0 : Subjects.Min(s => s.AssessmentCount);

    /// <summary>Largest number of post-baseline assessments per plotted subject.</summary>
    public int MaxAssessments => Subjects.Count == 0 ? 0 : Subjects.Max(s => s.AssessmentCount);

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
    public static string FormatPercent(double value) => WaterfallPlotData.FormatPercent(value);

    /// <summary>Formats an axis tick percentage, for example "-30%" or "0%".</summary>
    public static string FormatTickPercent(double value) => WaterfallPlotData.FormatTickPercent(value);

    /// <summary>Formats a measurement without a unit, for example "15.7".</summary>
    public static string FormatNumber(double value) => WaterfallPlotData.FormatNumber(value);

    /// <summary>Formats a signed measurement without a unit, for example "+7.5" or "-8.9".</summary>
    public static string FormatSignedNumber(double value) => WaterfallPlotData.FormatSignedNumber(value);

    /// <summary>Formats a day count with at most one decimal, for example "50" or "1104".</summary>
    public static string FormatDay(double value)
    {
        var rounded = Math.Round(value, 1, MidpointRounding.AwayFromZero);
        if (rounded == 0d)
        {
            rounded = 0d;
        }

        return rounded.ToString("0.#", CultureInfo.InvariantCulture);
    }

    /// <summary>Formats a measurement with the parameter unit, for example "15.7 mm".</summary>
    public string FormatValueWithUnit(double value, bool signed = false)
    {
        var text = signed ? FormatSignedNumber(value) : FormatNumber(value);
        return string.IsNullOrEmpty(ValueUnit) ? text : $"{text} {ValueUnit}";
    }

    private double ExtremumTime(bool findMax)
    {
        var result = 0d;
        var hasValue = false;
        foreach (var subject in Subjects)
        {
            foreach (var point in subject.Points)
            {
                if (!hasValue)
                {
                    result = point.TimeDays;
                    hasValue = true;
                }
                else
                {
                    result = findMax ? Math.Max(result, point.TimeDays) : Math.Min(result, point.TimeDays);
                }
            }
        }

        return result;
    }

    private double ExtremumPercent(bool findMax)
    {
        var result = 0d;
        var hasValue = false;
        foreach (var subject in Subjects)
        {
            foreach (var point in subject.Points)
            {
                if (!hasValue)
                {
                    result = point.PercentChange;
                    hasValue = true;
                }
                else
                {
                    result = findMax ? Math.Max(result, point.PercentChange) : Math.Min(result, point.PercentChange);
                }
            }
        }

        return result;
    }
}

/// <summary>Outcome of a <c>SpiderBuilder.Build</c> call: either data or a user-facing error message.</summary>
public sealed class SpiderBuildResult
{
    private SpiderBuildResult(SpiderPlotData? data, string? error)
    {
        Data = data;
        Error = error;
    }

    public SpiderPlotData? Data { get; }

    public string? Error { get; }

    public bool IsSuccess => Data is not null;

    internal static SpiderBuildResult Success(SpiderPlotData data) => new(data, null);

    internal static SpiderBuildResult Failure(string error) => new(null, error);
}
