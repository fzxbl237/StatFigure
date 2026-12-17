namespace StatFigure.Core.Charts.PoolPlot;

/// <summary>Order in which subjects are stacked from top to bottom in the pool plot.</summary>
public enum PoolPlotSortOrder
{
    /// <summary>Longest duration first (default).</summary>
    DurationDescending,

    /// <summary>Shortest duration first.</summary>
    DurationAscending,

    /// <summary>Grouped by treatment, longest duration first inside each group.</summary>
    GroupThenDuration,
}

/// <summary>What the pool plot should show.</summary>
/// <param name="ParamCode">Analysis parameter (PARAMCD) to plot.</param>
/// <param name="SortOrder">Order in which subject lanes are stacked.</param>
/// <param name="GroupVariable">
/// Optional column used to group the subjects; <see langword="null"/> auto-detects the treatment variable (TRTP ...).
/// </param>
public sealed record PoolPlotRequest(
    string ParamCode,
    PoolPlotSortOrder SortOrder = PoolPlotSortOrder.DurationDescending,
    string? GroupVariable = null);

/// <summary>One PARAMCD value available in an ADTTE dataset.</summary>
public sealed record PoolParameterOption(string Code, string Name, int Count);

/// <summary>A treatment group shown in the legend; <see cref="ColorIndex"/> selects its palette slot.</summary>
public sealed record PoolPlotGroup(string Name, int Count, int ColorIndex);

/// <summary>Overall response category of a tumour assessment marker (ADRS OVRLRESP).</summary>
public enum ResponseCategory
{
    /// <summary>CR: complete response.</summary>
    CompleteResponse,

    /// <summary>PR: partial response.</summary>
    PartialResponse,

    /// <summary>SD: stable disease.</summary>
    StableDisease,

    /// <summary>PD: progressive disease.</summary>
    ProgressiveDisease,

    /// <summary>NE / unknown / any other AVALC value.</summary>
    NotEvaluable,
}

/// <summary>Labels and parsing rules shared by the response markers.</summary>
public static class ResponseCategories
{
    /// <summary>PARAMCD of the overall response records used as pool plot markers.</summary>
    public const string ParameterCode = "OVRLRESP";

    /// <summary>Chinese display label of a response category.</summary>
    public static string Label(ResponseCategory category) => category switch
    {
        ResponseCategory.CompleteResponse => "完全缓解",
        ResponseCategory.PartialResponse => "部分缓解",
        ResponseCategory.StableDisease => "疾病稳定",
        ResponseCategory.ProgressiveDisease => "疾病进展",
        _ => "无法评估",
    };

    /// <summary>Short RECIST code of a response category, for example PR.</summary>
    public static string Code(ResponseCategory category) => category switch
    {
        ResponseCategory.CompleteResponse => "CR",
        ResponseCategory.PartialResponse => "PR",
        ResponseCategory.StableDisease => "SD",
        ResponseCategory.ProgressiveDisease => "PD",
        _ => "NE",
    };

    /// <summary>Maps an ADRS AVALC value to a response category.</summary>
    public static ResponseCategory Parse(string? code) => code?.Trim().ToUpperInvariant() switch
    {
        "CR" => ResponseCategory.CompleteResponse,
        "PR" => ResponseCategory.PartialResponse,
        "SD" => ResponseCategory.StableDisease,
        "PD" => ResponseCategory.ProgressiveDisease,
        _ => ResponseCategory.NotEvaluable,
    };
}

/// <summary>One tumour assessment (ADRS OVRLRESP) drawn as a marker on a subject's bar.</summary>
public sealed record PoolPlotMarker
{
    /// <summary>Time from the subject's interval start, in the same unit as the bar's duration.</summary>
    public required double Time { get; init; }

    /// <summary>Response code as recorded in ADRS AVALC, for example PR.</summary>
    public required string Code { get; init; }

    /// <summary>Response category that selects the marker colour and shape.</summary>
    public required ResponseCategory Category { get; init; }

    /// <summary>Assessment visit text (VISIT), when present.</summary>
    public string? Visit { get; init; }

    /// <summary>Assessment date (ADT), formatted when present.</summary>
    public string? Date { get; init; }

    /// <summary>Chinese label of <see cref="Category"/>.</summary>
    public string Label => ResponseCategories.Label(Category);
}

/// <summary>One subject lane of the pool plot.</summary>
public sealed class PoolPlotSubject
{
    /// <summary>Short subject identifier (SUBJID when available, otherwise USUBJID).</summary>
    public required string SubjectId { get; init; }

    /// <summary>Unique subject identifier (USUBJID).</summary>
    public required string UniqueId { get; init; }

    /// <summary>Treatment group label (TRTP / TRTA / ARM).</summary>
    public required string Group { get; init; }

    /// <summary>Index into <see cref="PoolPlotData.Groups"/>.</summary>
    public required int GroupIndex { get; init; }

    /// <summary>Analysis value (AVAL): time on study, usually in months.</summary>
    public required double Duration { get; init; }

    /// <summary>True when CNSR = 1 (censored, no event of interest).</summary>
    public required bool IsCensored { get; init; }

    /// <summary>Event or censoring description (EVNTDESC), when present.</summary>
    public string? EventDescription { get; init; }

    /// <summary>Start date of the time-to-event interval (STARTDT), formatted when present.</summary>
    public string? StartDate { get; init; }

    /// <summary>Analysis date (ADT), formatted when present.</summary>
    public string? EndDate { get; init; }

    /// <summary>Status label in Chinese: 事件 or 删失.</summary>
    public string StatusText => IsCensored ? "删失" : "事件";

    /// <summary>Tumour assessment markers (ADRS OVRLRESP) inside the bar, ordered by time.</summary>
    public IReadOnlyList<PoolPlotMarker> Markers { get; init; } = [];
}

/// <summary>Everything the pool chart control needs to draw one parameter of an ADTTE dataset.</summary>
public sealed class PoolPlotData
{
    /// <summary>ADTTE member name.</summary>
    public required string DatasetName { get; init; }

    /// <summary>PARAMCD value, for example OS.</summary>
    public required string ParameterCode { get; init; }

    /// <summary>PARAM text, for example "Overall Survival (months)".</summary>
    public required string ParameterName { get; init; }

    /// <summary>Display unit derived from PARAM, for example 个月.</summary>
    public required string TimeUnit { get; init; }

    /// <summary>Variable the treatment groups came from (TRTP, TRTA, ARM ...).</summary>
    public required string GroupVariable { get; init; }

    /// <summary>Treatment groups in legend order.</summary>
    public required IReadOnlyList<PoolPlotGroup> Groups { get; init; }

    /// <summary>Subjects in drawing order (top to bottom).</summary>
    public required IReadOnlyList<PoolPlotSubject> Subjects { get; init; }

    public required int EventCount { get; init; }

    public required int CensoredCount { get; init; }

    /// <summary>Rows of the parameter that could not be plotted (missing AVAL).</summary>
    public required int ExcludedCount { get; init; }

    public required double MinDuration { get; init; }

    public required double MaxDuration { get; init; }

    public required double MedianDuration { get; init; }

    /// <summary>Axis title, for example "持续时间（个月）".</summary>
    public string ValueAxisTitle => string.IsNullOrEmpty(TimeUnit) ? "持续时间" : $"持续时间（{TimeUnit}）";

    /// <summary>Dataset that supplied the response markers (ADRS), or <see langword="null"/> when none were drawn.</summary>
    public string? MarkerDatasetName { get; init; }

    /// <summary>PARAMCD of the marker records.</summary>
    public string MarkerParameterCode { get; init; } = ResponseCategories.ParameterCode;

    /// <summary>Number of response markers drawn on the bars.</summary>
    public int MarkerCount { get; init; }

    /// <summary>Response categories present among the drawn markers, in display order.</summary>
    public IReadOnlyList<ResponseCategory> MarkerCategories { get; init; } = [];

    /// <summary>True when at least one response marker is drawn.</summary>
    public bool HasMarkers => MarkerCount > 0;

    /// <summary>Number of markers of one category across all subjects.</summary>
    public int CountMarkers(ResponseCategory category)
    {
        var count = 0;
        foreach (var subject in Subjects)
        {
            foreach (var marker in subject.Markers)
            {
                if (marker.Category == category)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>Text for a duration value, for example "37.03 个月".</summary>
    public string FormatDuration(double value)
        => string.IsNullOrEmpty(TimeUnit) ? value.ToString("0.00") : $"{value.ToString("0.00")} {TimeUnit}";
}

/// <summary>Outcome of a <c>PoolPlotBuilder.Build</c> call: either data or a user-facing error message.</summary>
public sealed class PoolPlotBuildResult
{
    private PoolPlotBuildResult(PoolPlotData? data, string? error)
    {
        Data = data;
        Error = error;
    }

    public PoolPlotData? Data { get; }

    public string? Error { get; }

    public bool IsSuccess => Data is not null;

    internal static PoolPlotBuildResult Success(PoolPlotData data) => new(data, null);

    internal static PoolPlotBuildResult Failure(string error) => new(null, error);
}
