using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Waterfall;
using StatFigure.Core.Xpt;

namespace StatFigure.Core.Charts.Box;

/// <summary>
/// Turns a BDS-style dataset (PARAMCD + numeric AVAL, optionally grouped by a treatment variable) into per-group
/// box-plot statistics: quartiles (linear interpolation), 1.5 × IQR whiskers, outliers and the raw observations.
/// </summary>
public static class BoxBuilder
{
    /// <summary>Variables that must exist for a box plot.</summary>
    public static readonly IReadOnlyList<string> CoreColumns = ["USUBJID", "PARAMCD", "AVAL"];

    /// <summary>Flag column that marks baseline records when present.</summary>
    public const string BaselineFlagColumn = "ABLFL";

    /// <summary>True when the table carries the columns needed to draw a box plot.</summary>
    public static bool CanBuild(XptTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        if (table.MissingColumns(CoreColumns).Count > 0)
        {
            return false;
        }

        return table.FindColumn("AVAL") is { IsNumeric: true };
    }

    /// <summary>Lists the PARAMCD values that have at least one numeric AVAL observation.</summary>
    public static IReadOnlyList<PoolParameterOption> ListParameters(XptTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (!CanBuild(table))
        {
            return [];
        }

        var result = new List<PoolParameterOption>();
        foreach (var option in PoolPlotBuilder.ListParameters(table))
        {
            var build = Build(table, new BoxPlotRequest(option.Code));
            if (build.Data is { TotalObservations: > 0 } data)
            {
                result.Add(new PoolParameterOption(data.ParameterCode, data.ParameterName, data.TotalSubjects));
            }
        }

        return result;
    }

    /// <summary>
    /// Builds the box plot data for one PARAMCD value. Observations are grouped by the treatment variable found in the
    /// table (otherwise all records form one "全部受试者" group). With <see cref="BoxPlotRequest.BaselineOnly"/> and an
    /// ABLFL column present, only records with ABLFL = "Y" are kept.
    /// </summary>
    public static BoxBuildResult Build(XptTable table, BoxPlotRequest request)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(request);

        var missing = FindMissing(table);
        if (missing.Count > 0)
        {
            return BoxBuildResult.Failure(
                $"箱线图需要包含 USUBJID、PARAMCD 及数值型 AVAL 的 BDS 数据集，当前数据集缺少：{string.Join("、", missing)}。");
        }

        var code = request.ParamCode?.Trim() ?? string.Empty;
        if (code.Length == 0)
        {
            return BoxBuildResult.Failure("请选择用于箱线图的分析参数（PARAMCD）。");
        }

        var uniqueColumn = table.FindColumn("USUBJID")!;
        var codeColumn = table.FindColumn("PARAMCD")!;
        var avalColumn = table.FindColumn("AVAL")!;
        var paramColumn = table.FindColumn("PARAM");
        var baselineColumn = table.FindColumn(BaselineFlagColumn);
        var baselineFilter = request.BaselineOnly && baselineColumn is not null;

        var groupColumn = AdtteSupport.FindGroupColumn(table, out var groupVariable, request.GroupVariable);
        var groupNumberColumn = AdtteSupport.FindGroupNumberColumn(table, groupColumn, request.GroupVariable);
        var codeUpper = code.ToUpperInvariant();

        string? firstParamText = null;
        var matchedRows = 0;
        var skippedCount = 0;
        var accumulators = new Dictionary<string, GroupAccumulator>(StringComparer.OrdinalIgnoreCase);
        var groupOrder = new List<string>();
        var overallSubjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allValues = new List<double>();

        for (var row = 0; row < table.RowCount; row++)
        {
            var rowCode = codeColumn.GetString(row)?.Trim();
            if (!string.Equals(rowCode, code, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            matchedRows++;
            firstParamText ??= paramColumn?.GetString(row)?.Trim();

            if (baselineFilter
                && !string.Equals(baselineColumn!.GetString(row)?.Trim(), "Y", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = WaterfallBuilder.Finite(avalColumn, row);
            if (value is null || !double.IsFinite(value.Value))
            {
                skippedCount++;
                continue;
            }

            var uniqueId = uniqueColumn.GetString(row)?.Trim();
            if (string.IsNullOrEmpty(uniqueId))
            {
                uniqueId = $"ROW-{row + 1}";
            }

            string groupName;
            if (groupColumn is null)
            {
                groupName = groupVariable;
            }
            else
            {
                groupName = AdtteSupport.ReadGroup(groupColumn, row) ?? string.Empty;
                if (groupName.Length == 0)
                {
                    groupName = "未分组";
                }
            }

            if (!accumulators.TryGetValue(groupName, out var accumulator))
            {
                accumulator = new GroupAccumulator(groupName);
                accumulators[groupName] = accumulator;
                groupOrder.Add(groupName);
                var number = groupNumberColumn?.GetNumber(row);
                if (number is not null && double.IsFinite(number.Value))
                {
                    accumulator.Number = number.Value;
                }
            }

            accumulator.Values.Add(value.Value);
            accumulator.Subjects.Add(uniqueId);
            overallSubjects.Add(uniqueId);
            allValues.Add(value.Value);
        }

        if (matchedRows == 0)
        {
            return BoxBuildResult.Failure($"PARAMCD = {codeUpper} 没有可用于箱线图的记录。");
        }

        if (allValues.Count == 0)
        {
            return BoxBuildResult.Failure(
                baselineFilter
                    ? $"PARAMCD = {codeUpper} 没有基线（ABLFL = Y）的数值记录。"
                    : $"PARAMCD = {codeUpper} 没有可用于箱线图的数值记录（AVAL 均为缺失或非数值）。");
        }

        if (groupColumn is not null && groupOrder.Count > 1)
        {
            var groupCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var groupNumbers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in groupOrder)
            {
                groupCounts[name] = accumulators[name].Values.Count;
                if (accumulators[name].Number is { } number)
                {
                    groupNumbers[name] = number;
                }
            }

            AdtteSupport.OrderGroups(groupOrder, groupCounts, groupNumbers, groupColumn);
        }

        var groups = new List<BoxGroupData>(groupOrder.Count);
        for (var i = 0; i < groupOrder.Count; i++)
        {
            var accumulator = accumulators[groupOrder[i]];
            groups.Add(BuildGroup(accumulator, i));
        }

        var pooled = allValues.ToArray();
        Array.Sort(pooled);
        var parameterName = WaterfallBuilder.ResolveParameterName(table, codeUpper, firstParamText);
        var data = new BoxPlotData
        {
            DatasetName = table.Name,
            ParameterCode = codeUpper,
            ParameterName = parameterName,
            ValueUnit = WaterfallBuilder.ResolveUnit(parameterName),
            GroupVariable = groupVariable,
            Groups = groups,
            PooledQ1 = Quantile(pooled, 0.25d),
            PooledMedian = Quantile(pooled, 0.5d),
            PooledQ3 = Quantile(pooled, 0.75d),
            TotalSubjects = overallSubjects.Count,
            HasBaselineFlag = baselineColumn is not null,
            BaselineOnly = baselineFilter,
            SkippedCount = skippedCount,
        };

        return BoxBuildResult.Success(data);
    }

    /// <summary>Computes quartiles with linear interpolation between order statistics (R type 7 / numpy default).</summary>
    internal static double Quantile(double[] sorted, double p)
    {
        if (sorted.Length == 0)
        {
            return 0d;
        }

        if (sorted.Length == 1)
        {
            return sorted[0];
        }

        var rank = Math.Clamp(p, 0d, 1d) * (sorted.Length - 1);
        var lower = (int)Math.Floor(rank);
        var upper = (int)Math.Ceiling(rank);
        if (lower == upper)
        {
            return sorted[lower];
        }

        var fraction = rank - lower;
        return sorted[lower] + (sorted[upper] - sorted[lower]) * fraction;
    }

    private static BoxGroupData BuildGroup(GroupAccumulator accumulator, int index)
    {
        var sorted = accumulator.Values.ToArray();
        Array.Sort(sorted);
        var q1 = Quantile(sorted, 0.25d);
        var median = Quantile(sorted, 0.5d);
        var q3 = Quantile(sorted, 0.75d);
        var iqr = q3 - q1;
        var lowerFence = q1 - 1.5d * iqr;
        var upperFence = q3 + 1.5d * iqr;

        var lowerWhisker = sorted[0];
        foreach (var value in sorted)
        {
            if (value >= lowerFence - 1e-9d)
            {
                lowerWhisker = value;
                break;
            }
        }

        var upperWhisker = sorted[^1];
        for (var i = sorted.Length - 1; i >= 0; i--)
        {
            if (sorted[i] <= upperFence + 1e-9d)
            {
                upperWhisker = sorted[i];
                break;
            }
        }

        var outliers = new List<double>();
        double sum = 0d;
        foreach (var value in sorted)
        {
            sum += value;
            if (value < lowerWhisker - 1e-9d || value > upperWhisker + 1e-9d)
            {
                outliers.Add(value);
            }
        }

        return new BoxGroupData
        {
            Group = accumulator.Group,
            GroupIndex = index,
            Values = sorted,
            Outliers = outliers,
            ObservationCount = sorted.Length,
            SubjectCount = accumulator.Subjects.Count,
            Min = sorted[0],
            Q1 = q1,
            Median = median,
            Q3 = q3,
            Max = sorted[^1],
            LowerWhisker = lowerWhisker,
            UpperWhisker = upperWhisker,
            Mean = sum / sorted.Length,
        };
    }

    private static List<string> FindMissing(XptTable table)
    {
        var missing = new List<string>();
        foreach (var name in CoreColumns)
        {
            var column = table.FindColumn(name);
            if (column is null)
            {
                missing.Add(name);
            }
            else if (name == "AVAL" && !column.IsNumeric)
            {
                missing.Add("AVAL（数值型）");
            }
        }

        return missing;
    }

    private sealed class GroupAccumulator
    {
        public GroupAccumulator(string group)
        {
            Group = group;
        }

        public string Group { get; }

        public List<double> Values { get; } = [];

        public HashSet<string> Subjects { get; } = new(StringComparer.OrdinalIgnoreCase);

        public double? Number { get; set; }
    }
}
