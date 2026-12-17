namespace StatFigure.Core.Charts.Km;

/// <summary>What the Kaplan-Meier chart should show.</summary>
/// <param name="ParamCode">Analysis parameter (PARAMCD) to plot.</param>
/// <param name="GroupVariable">
/// Optional column used to group the curves; <see langword="null"/> auto-detects the treatment variable (TRTP ...).
/// </param>
public sealed record KmRequest(string ParamCode, string? GroupVariable = null);

/// <summary>One step of a Kaplan-Meier survival curve with its pointwise 95% confidence interval (Greenwood, log-log).</summary>
public sealed record KmStepPoint(double Time, double Survival, double Lower, double Upper);

/// <summary>A censoring mark drawn on the survival curve at the survival estimate in force at <see cref="Time"/>.</summary>
public sealed record KmCensorMark(double Time, double Survival);

/// <summary>Kaplan-Meier curve and summary numbers of one treatment group.</summary>
public sealed class KmGroupCurve
{
    /// <summary>Treatment group label (TRTP / TRTA / ARM).</summary>
    public required string Name { get; init; }

    /// <summary>Palette slot used to colour the curve.</summary>
    public required int ColorIndex { get; init; }

    public required int SubjectCount { get; init; }

    public required int EventCount { get; init; }

    public required int CensoredCount { get; init; }

    /// <summary>Step points ordered by time; always starts with (0, 1, 1, 1).</summary>
    public required IReadOnlyList<KmStepPoint> Points { get; init; }

    /// <summary>Censoring times in ascending order.</summary>
    public required IReadOnlyList<KmCensorMark> CensorMarks { get; init; }

    /// <summary>Smallest time where S(t) &lt;= 0.5, or <see langword="null"/> when survival never reaches 50%.</summary>
    public double? MedianSurvival { get; init; }

    /// <summary>
    /// Lower 95% confidence limit of the median: the first time the pointwise lower bound falls to 0.5 or below
    /// (Brookmeyer-Crowley). <see langword="null"/> when there is no median.
    /// </summary>
    public double? MedianCiLower { get; init; }

    /// <summary>
    /// Upper 95% confidence limit of the median: the first time the pointwise upper bound drops below 0.5.
    /// <see langword="null"/> when the upper limit is not reached within follow-up.
    /// </summary>
    public double? MedianCiUpper { get; init; }

    /// <summary>Number of subjects still at risk at each time of <see cref="KmPlotData.RiskTimes"/>.</summary>
    public required IReadOnlyList<int> AtRisk { get; init; }

    /// <summary>Ascending observation times (events and censorings) of the group.</summary>
    public required IReadOnlyList<double> ObservationTimes { get; init; }

    /// <summary>Largest observed time in the group; the curve is drawn up to this point.</summary>
    public double LastObservationTime => ObservationTimes.Count > 0 ? ObservationTimes[^1] : 0d;

    /// <summary>Number of subjects with an observation time at or after <paramref name="time"/>.</summary>
    public int AtRiskAt(double time)
    {
        var count = 0;
        foreach (var observation in ObservationTimes)
        {
            if (observation >= time - 1e-9d)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>The step in force at <paramref name="time"/> (survival and confidence bounds), or <see langword="null"/> before time 0.</summary>
    public KmStepPoint? PointAt(double time)
    {
        if (time < 0d || Points.Count == 0)
        {
            return null;
        }

        KmStepPoint? current = null;
        foreach (var point in Points)
        {
            if (point.Time > time)
            {
                break;
            }

            current = point;
        }

        return current;
    }

    /// <summary>Kaplan-Meier estimate S(t) at <paramref name="time"/>.</summary>
    public double SurvivalAt(double time) => PointAt(time)?.Survival ?? 1d;
}

/// <summary>Everything the Kaplan-Meier chart control needs to draw one parameter of an ADTTE dataset.</summary>
public sealed class KmPlotData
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

    /// <summary>One curve per treatment group, in legend order.</summary>
    public required IReadOnlyList<KmGroupCurve> Groups { get; init; }

    /// <summary>Shared time ticks of the x axis and of the number-at-risk table; the last one is the axis maximum.</summary>
    public required IReadOnlyList<double> RiskTimes { get; init; }

    public required int EventCount { get; init; }

    public required int CensoredCount { get; init; }

    /// <summary>Rows of the parameter that could not be plotted (missing AVAL).</summary>
    public required int ExcludedCount { get; init; }

    /// <summary>Largest observed time (event or censoring).</summary>
    public required double MaxTime { get; init; }

    /// <summary>Log-rank chi-square over all groups; <see langword="null"/> when there is only one group.</summary>
    public double? LogRankChiSquare { get; init; }

    /// <summary>P value of the log-rank test; <see langword="null"/> when there is only one group.</summary>
    public double? LogRankPValue { get; init; }

    public int LogRankDegreesOfFreedom { get; init; }

    /// <summary>Axis title, for example "时间（个月）".</summary>
    public string ValueAxisTitle => string.IsNullOrEmpty(TimeUnit) ? "时间" : $"时间（{TimeUnit}）";

    /// <summary>Text for a time value, for example "37.03 个月".</summary>
    public string FormatTime(double value)
        => string.IsNullOrEmpty(TimeUnit) ? value.ToString("0.00") : $"{value.ToString("0.00")} {TimeUnit}";

    /// <summary>Text for an optional time value; <see langword="null"/> becomes "未达到".</summary>
    public string FormatTimeOrNotReached(double? value) => value is { } v ? FormatTime(v) : "未达到";

    /// <summary>Text for the 95% confidence interval of a group's median, for example "5.06 个月 – 未达到".</summary>
    public string FormatMedianCi(KmGroupCurve group)
        => group.MedianCiLower is null && group.MedianCiUpper is null
            ? "—"
            : $"{FormatTimeOrNotReached(group.MedianCiLower)} – {FormatTimeOrNotReached(group.MedianCiUpper)}";
}

/// <summary>Outcome of <see cref="KmBuilder.Build"/>: either data or a user-facing error message.</summary>
public sealed class KmBuildResult
{
    private KmBuildResult(KmPlotData? data, string? error)
    {
        Data = data;
        Error = error;
    }

    public KmPlotData? Data { get; }

    public string? Error { get; }

    public bool IsSuccess => Data is not null;

    internal static KmBuildResult Success(KmPlotData data) => new(data, null);

    internal static KmBuildResult Failure(string error) => new(null, error);
}
