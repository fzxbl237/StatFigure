using System.Globalization;
using StatFigure.Core.Charts.Waterfall;

namespace StatFigure.Core.Charts.Box;

/// <summary>What the box plot should show: one PARAMCD and whether only baseline (ABLFL = Y) records are kept.</summary>
/// <param name="ParamCode">Analysis parameter (PARAMCD) to plot.</param>
/// <param name="BaselineOnly">Keep only baseline records (ABLFL = Y) when the table has that column.</param>
/// <param name="GroupVariable">
/// Optional column used to group the boxes; <see langword="null"/> auto-detects the treatment variable (TRTP ...).
/// </param>
public sealed record BoxPlotRequest(string ParamCode, bool BaselineOnly = false, string? GroupVariable = null);

/// <summary>Distribution summary and raw observations of one treatment group for the box plot.</summary>
public sealed class BoxGroupData
{
    /// <summary>Treatment group label (TRTP / TRTA / ARM / TRT01P ...), or "全部受试者" when the table has no group variable.</summary>
    public required string Group { get; init; }

    /// <summary>Index of the group for palette lookups.</summary>
    public required int GroupIndex { get; init; }

    /// <summary>All plotted observations in ascending order.</summary>
    public required IReadOnlyList<double> Values { get; init; }

    /// <summary>Observations outside the 1.5 × IQR whiskers, ascending.</summary>
    public required IReadOnlyList<double> Outliers { get; init; }

    /// <summary>Number of observations (rows) in the group.</summary>
    public required int ObservationCount { get; init; }

    /// <summary>Distinct subjects contributing to the group.</summary>
    public required int SubjectCount { get; init; }

    /// <summary>Smallest observation.</summary>
    public required double Min { get; init; }

    /// <summary>Lower quartile (Q1, linear interpolation).</summary>
    public required double Q1 { get; init; }

    /// <summary>Median (Q2).</summary>
    public required double Median { get; init; }

    /// <summary>Upper quartile (Q3).</summary>
    public required double Q3 { get; init; }

    /// <summary>Largest observation.</summary>
    public required double Max { get; init; }

    /// <summary>End of the lower whisker: smallest observation at or above Q1 − 1.5 × IQR.</summary>
    public required double LowerWhisker { get; init; }

    /// <summary>End of the upper whisker: largest observation at or below Q3 + 1.5 × IQR.</summary>
    public required double UpperWhisker { get; init; }

    /// <summary>Arithmetic mean of the observations.</summary>
    public required double Mean { get; init; }

    /// <summary>Interquartile range (Q3 − Q1).</summary>
    public double Iqr => Q3 - Q1;

    public bool HasOutliers => Outliers.Count > 0;
}

/// <summary>Everything the box chart control needs to draw one parameter of a BDS-style dataset.</summary>
public sealed class BoxPlotData
{
    /// <summary>Dataset member name.</summary>
    public required string DatasetName { get; init; }

    /// <summary>PARAMCD value, for example TEMP or SUMDIAM.</summary>
    public required string ParameterCode { get; init; }

    /// <summary>PARAM text, for example "Sum of Diameter (mm)".</summary>
    public required string ParameterName { get; init; }

    /// <summary>Display unit derived from PARAM, for example mm.</summary>
    public required string ValueUnit { get; init; }

    /// <summary>Variable the treatment groups came from, or "全部受试者" when there is no group variable.</summary>
    public required string GroupVariable { get; init; }

    /// <summary>Group distributions in display order.</summary>
    public required IReadOnlyList<BoxGroupData> Groups { get; init; }

    /// <summary>Pooled quartiles across all plotted observations of all groups.</summary>
    public required double PooledQ1 { get; init; }

    /// <summary>Pooled median across all plotted observations of all groups.</summary>
    public required double PooledMedian { get; init; }

    /// <summary>Pooled upper quartile across all plotted observations of all groups.</summary>
    public required double PooledQ3 { get; init; }

    /// <summary>Distinct subjects across all groups.</summary>
    public required int TotalSubjects { get; init; }

    /// <summary>True when the source table carries an ABLFL column.</summary>
    public bool HasBaselineFlag { get; init; }

    /// <summary>True when only ABLFL = Y records were kept.</summary>
    public bool BaselineOnly { get; init; }

    /// <summary>Rows with this PARAMCD that were skipped because AVAL was missing or non-numeric.</summary>
    public int SkippedCount { get; init; }

    /// <summary>Total plotted observations across all groups.</summary>
    public int TotalObservations
    {
        get
        {
            var total = 0;
            foreach (var group in Groups)
            {
                total += group.ObservationCount;
            }

            return total;
        }
    }

    /// <summary>Total outliers across all groups.</summary>
    public int TotalOutliers
    {
        get
        {
            var total = 0;
            foreach (var group in Groups)
            {
                total += group.Outliers.Count;
            }

            return total;
        }
    }

    /// <summary>Smallest plotted observation across all groups.</summary>
    public double MinValue => Groups.Count == 0 ? 0d : Groups.Min(g => g.Min);

    /// <summary>Largest plotted observation across all groups.</summary>
    public double MaxValue => Groups.Count == 0 ? 0d : Groups.Max(g => g.Max);

    /// <summary>Smallest group observation count.</summary>
    public int MinGroupSubjects => Groups.Count == 0 ? 0 : Groups.Min(g => g.SubjectCount);

    /// <summary>Largest group observation count.</summary>
    public int MaxGroupSubjects => Groups.Count == 0 ? 0 : Groups.Max(g => g.SubjectCount);

    /// <summary>Pooled interquartile range across all plotted observations.</summary>
    public double PooledIqr => PooledQ3 - PooledQ1;

    /// <summary>Formats a measurement without a unit, for example "15.7".</summary>
    public static string FormatValue(double value) => WaterfallPlotData.FormatNumber(value);

    /// <summary>Formats a measurement with the parameter unit, for example "15.7 mm".</summary>
    public string FormatValueWithUnit(double value)
    {
        var text = FormatValue(value);
        return string.IsNullOrEmpty(ValueUnit) ? text : $"{text} {ValueUnit}";
    }

    /// <summary>Formats a measurement for an axis tick, keeping one decimal when needed.</summary>
    public static string FormatTick(double value)
    {
        var rounded = Math.Round(value, 2);
        if (Math.Abs(rounded) < 1e-9d)
        {
            rounded = 0d;
        }

        return rounded.ToString("0.##", CultureInfo.InvariantCulture);
    }
}

/// <summary>Outcome of a <c>BoxBuilder.Build</c> call: either data or a user-facing error message.</summary>
public sealed class BoxBuildResult
{
    private BoxBuildResult(BoxPlotData? data, string? error)
    {
        Data = data;
        Error = error;
    }

    public BoxPlotData? Data { get; }

    public string? Error { get; }

    public bool IsSuccess => Data is not null;

    internal static BoxBuildResult Success(BoxPlotData data) => new(data, null);

    internal static BoxBuildResult Failure(string error) => new(null, error);
}
