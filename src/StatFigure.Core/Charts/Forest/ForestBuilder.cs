using StatFigure.Core.Charts.Km;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Waterfall;
using StatFigure.Core.Xpt;

namespace StatFigure.Core.Charts.Forest;

/// <summary>
/// Turns an ADTTE dataset (optionally joined with a subject-level dataset such as ADSL for baseline subgroup
/// variables) into a two-arm forest plot: Peto one-step hazard ratios with 95% confidence intervals for the overall
/// population and for each categorical subgroup, plus a chi-square interaction test per subgroup dimension.
/// </summary>
public static class ForestBuilder
{
    /// <summary>Variables that must exist for a forest plot.</summary>
    public static readonly IReadOnlyList<string> CoreColumns = ["USUBJID", "PARAMCD", "AVAL", "CNSR"];

    private const double Z95 = 1.959963984540054d;

    private static readonly DimensionSpec[] Dimensions =
    [
        new DimensionSpec
        {
            Title = "年龄",
            FindColumn = table => table.FindColumn("AGE") is { IsNumeric: true } age ? age : null,
            Read = (column, row) =>
            {
                var age = column.GetNumber(row);
                if (age is null || !double.IsFinite(age.Value))
                {
                    return null;
                }

                return age.Value < 65d ? "<65 岁" : "≥65 岁";
            },
            Order = ["<65 岁", "≥65 岁"],
        },
        new DimensionSpec
        {
            Title = "性别",
            FindColumn = table => table.FindColumn("SEX") is { IsCharacter: true } sex ? sex : null,
            Read = (column, row) => MapCode(column.GetString(row), "F", "女性", "M", "男性"),
            Order = ["女性", "男性"],
        },
        new DimensionSpec
        {
            Title = "种族",
            FindColumn = table => table.FindColumn("RACE") is { IsCharacter: true } race ? race : null,
            Read = (column, row) => MapRace(column.GetString(row)),
            Order = [],
        },
        new DimensionSpec
        {
            Title = "ECOG 评分",
            FindColumn = table => table.FindColumn("ECOGBL") ?? table.FindColumn("ECOG"),
            Read = ReadText,
            Order = [],
            SortAlphabetically = true,
        },
        new DimensionSpec
        {
            Title = "临床分期",
            FindColumn = table => table.FindColumn("MHCLSTA") ?? table.FindColumn("CLINSTG") ?? table.FindColumn("STAGE"),
            Read = ReadText,
            Order = [],
        },
        new DimensionSpec
        {
            Title = "研究部分",
            FindColumn = table => table.FindColumn("STUPAR"),
            Read = ReadText,
            Order = [],
        },
    ];

    /// <summary>True when the table carries the columns needed to compare two treatment groups.</summary>
    public static bool CanBuild(XptTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        if (table.MissingColumns(CoreColumns).Count > 0)
        {
            return false;
        }

        return table.FindColumn("AVAL") is { IsNumeric: true } && table.FindColumn("CNSR") is { IsNumeric: true };
    }

    /// <summary>Lists the PARAMCD values that have at least two treatment groups with usable time-to-event records.</summary>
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
            var build = Build(table, new ForestRequest(option.Code));
            if (build.Data is { Overall.Total: > 0 } data)
            {
                result.Add(new PoolParameterOption(data.ParameterCode, data.ParameterName, data.TotalSubjects));
            }
        }

        return result;
    }

    /// <summary>
    /// Builds the forest plot data for one PARAMCD value. The hazard ratio compares
    /// <see cref="ForestRequest.ExperimentalGroup"/> against <see cref="ForestRequest.ReferenceGroup"/> (defaults:
    /// the last and first treatment group in display order). When <paramref name="subgroupTable"/> is a subject-level
    /// dataset (such as ADSL) containing a subgroup variable, that variable is read from it; otherwise the ADTTE table
    /// itself is used. Dimensions with fewer than two non-empty categories among the analysis subjects are omitted.
    /// </summary>
    public static ForestBuildResult Build(XptTable table, ForestRequest request, XptTable? subgroupTable = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(request);

        var missing = FindMissing(table);
        if (missing.Count > 0)
        {
            return ForestBuildResult.Failure(
                $"森林图需要 ADTTE 数据集（包含 USUBJID、PARAMCD、数值型 AVAL 与 CNSR），当前数据集缺少：{string.Join("、", missing)}。");
        }

        var code = request.ParamCode?.Trim() ?? string.Empty;
        if (code.Length == 0)
        {
            return ForestBuildResult.Failure("请选择用于森林图的分析参数（PARAMCD）。");
        }

        var uniqueColumn = table.FindColumn("USUBJID")!;
        var codeColumn = table.FindColumn("PARAMCD")!;
        var avalColumn = table.FindColumn("AVAL")!;
        var cnsrColumn = table.FindColumn("CNSR")!;
        var paramColumn = table.FindColumn("PARAM");

        var groupColumn = AdtteSupport.FindGroupColumn(table, out var groupVariable, request.GroupVariable);
        if (groupColumn is null)
        {
            return ForestBuildResult.Failure("森林图需要包含治疗组变量（TRTP、TRTA、ARM、TRT01P 等）。");
        }

        var groupNumberColumn = AdtteSupport.FindGroupNumberColumn(table, groupColumn, request.GroupVariable);
        var codeUpper = code.ToUpperInvariant();

        string? firstParamText = null;
        var excludedCount = 0;
        var groupOrder = new List<string>();
        var groupCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var groupNumbers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var seenSubjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var records = new List<AnalysisRecord>();

        for (var row = 0; row < table.RowCount; row++)
        {
            var rowCode = codeColumn.GetString(row)?.Trim();
            if (!string.Equals(rowCode, code, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            firstParamText ??= paramColumn?.GetString(row)?.Trim();

            var uniqueId = uniqueColumn.GetString(row)?.Trim();
            if (string.IsNullOrEmpty(uniqueId))
            {
                uniqueId = $"ROW-{row + 1}";
            }

            if (!seenSubjects.Add(uniqueId))
            {
                continue;
            }

            var time = WaterfallBuilder.Finite(avalColumn, row);
            var censor = WaterfallBuilder.Finite(cnsrColumn, row);
            if (time is null || censor is null || !double.IsFinite(time.Value))
            {
                excludedCount++;
                continue;
            }

            var groupName = AdtteSupport.ReadGroup(groupColumn, row);
            if (string.IsNullOrEmpty(groupName))
            {
                groupName = "未分组";
            }

            if (groupCounts.TryGetValue(groupName, out var existingCount))
            {
                groupCounts[groupName] = existingCount + 1;
            }
            else
            {
                groupOrder.Add(groupName);
                groupCounts[groupName] = 1;
                var number = groupNumberColumn?.GetNumber(row);
                if (number is not null && double.IsFinite(number.Value))
                {
                    groupNumbers[groupName] = number.Value;
                }
            }

            records.Add(new AnalysisRecord
            {
                UniqueId = uniqueId,
                Group = groupName,
                Time = time.Value,
                IsEvent = Math.Abs(censor.Value) < 1e-9d,
                Row = row,
            });
        }

        if (seenSubjects.Count == 0)
        {
            return ForestBuildResult.Failure($"PARAMCD = {codeUpper} 没有可用于森林图的时间至事件记录。");
        }

        if (records.Count == 0)
        {
            return ForestBuildResult.Failure($"PARAMCD = {codeUpper} 的记录缺少可用的 AVAL 或 CNSR，无法估计风险比。");
        }

        AdtteSupport.OrderGroups(groupOrder, groupCounts, groupNumbers, groupColumn);
        if (groupOrder.Count < 2)
        {
            return ForestBuildResult.Failure(
                $"森林图至少需要两个治疗组进行比较（PARAMCD = {codeUpper} 下仅有 {groupOrder.Count} 个治疗组）。");
        }

        var referenceName = string.IsNullOrWhiteSpace(request.ReferenceGroup) ? groupOrder[0] : request.ReferenceGroup.Trim();
        var experimentalName = string.IsNullOrWhiteSpace(request.ExperimentalGroup)
            ? groupOrder[^1]
            : request.ExperimentalGroup.Trim();

        var reference = MatchGroup(groupOrder, referenceName);
        if (reference is null)
        {
            return ForestBuildResult.Failure($"参照组 {referenceName} 不存在于 PARAMCD = {codeUpper} 的治疗组中。");
        }

        var experimental = MatchGroup(groupOrder, experimentalName);
        if (experimental is null)
        {
            return ForestBuildResult.Failure($"试验组 {experimentalName} 不存在于 PARAMCD = {codeUpper} 的治疗组中。");
        }

        if (string.Equals(experimental, reference, StringComparison.OrdinalIgnoreCase))
        {
            return ForestBuildResult.Failure("试验组与参照组不能相同，请选择两个不同的治疗组。");
        }

        var analysis = new List<AnalysisRecord>();
        foreach (var record in records)
        {
            if (string.Equals(record.Group, experimental, StringComparison.OrdinalIgnoreCase)
                || string.Equals(record.Group, reference, StringComparison.OrdinalIgnoreCase))
            {
                analysis.Add(record);
            }
        }

        var overallStats = ComputeStats(analysis, experimental, reference);
        var overall = CreateRow("总体", null, isOverall: true, overallStats);

        Dictionary<string, int>? subgroupRows = null;
        XptTable? subgroupSource = null;
        if (subgroupTable is not null && subgroupTable.FindColumn("USUBJID") is { IsCharacter: true } subgroupUid)
        {
            subgroupRows = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var row = 0; row < subgroupTable.RowCount; row++)
            {
                var id = subgroupUid.GetString(row)?.Trim();
                if (!string.IsNullOrEmpty(id))
                {
                    subgroupRows.TryAdd(id, row);
                }
            }

            subgroupSource = subgroupTable;
        }

        var matchedSubgroupSubjects = 0;
        if (subgroupRows is not null)
        {
            foreach (var record in analysis)
            {
                if (subgroupRows.ContainsKey(record.UniqueId))
                {
                    matchedSubgroupSubjects++;
                }
            }
        }

        var dimensions = new List<ForestDimension>();
        foreach (var spec in Dimensions)
        {
            var dimension = BuildDimension(spec, table, subgroupSource, subgroupRows, analysis, experimental, reference);
            if (dimension is not null)
            {
                dimensions.Add(dimension);
            }
        }

        var data = new ForestPlotData
        {
            DatasetName = table.Name,
            ParameterCode = codeUpper,
            ParameterName = WaterfallBuilder.ResolveParameterName(table, codeUpper, firstParamText),
            GroupVariable = groupVariable,
            Groups = groupOrder,
            ExperimentalGroup = experimental,
            ReferenceGroup = reference,
            Overall = overall,
            Dimensions = dimensions,
            SubgroupDatasetName = matchedSubgroupSubjects > 0 ? subgroupSource?.Name : null,
            ExcludedCount = excludedCount,
        };

        return ForestBuildResult.Success(data);
    }

    private static ForestDimension? BuildDimension(
        DimensionSpec spec,
        XptTable primaryTable,
        XptTable? subgroupSource,
        Dictionary<string, int>? subgroupRows,
        List<AnalysisRecord> analysis,
        string experimental,
        string reference)
    {
        XptColumn? column = null;
        var useSubgroup = false;
        if (subgroupSource is not null && subgroupRows is not null)
        {
            column = spec.FindColumn(subgroupSource);
            useSubgroup = column is not null;
        }

        if (column is null)
        {
            column = spec.FindColumn(primaryTable);
            if (column is null)
            {
                return null;
            }
        }

        var byCategory = new Dictionary<string, List<AnalysisRecord>>(StringComparer.Ordinal);
        var firstAppearance = new List<string>();
        foreach (var record in analysis)
        {
            int row;
            if (useSubgroup)
            {
                if (!subgroupRows!.TryGetValue(record.UniqueId, out row))
                {
                    continue;
                }
            }
            else
            {
                row = record.Row;
            }

            var category = spec.Read(column, row);
            if (string.IsNullOrEmpty(category))
            {
                continue;
            }

            if (!byCategory.TryGetValue(category, out var members))
            {
                members = [];
                byCategory[category] = members;
                firstAppearance.Add(category);
            }

            members.Add(record);
        }

        if (byCategory.Count < 2)
        {
            return null;
        }

        var ordered = new List<string>(byCategory.Count);
        foreach (var fixedCategory in spec.Order)
        {
            if (byCategory.ContainsKey(fixedCategory))
            {
                ordered.Add(fixedCategory);
            }
        }

        if (spec.SortAlphabetically)
        {
            var remaining = firstAppearance.Where(c => !ordered.Contains(c)).ToList();
            remaining.Sort(StringComparer.OrdinalIgnoreCase);
            ordered.AddRange(remaining);
        }
        else
        {
            foreach (var category in firstAppearance)
            {
                if (!ordered.Contains(category))
                {
                    ordered.Add(category);
                }
            }
        }

        var computed = new List<(string Category, CrudeStats Stats)>(ordered.Count);
        foreach (var category in ordered)
        {
            computed.Add((category, ComputeStats(byCategory[category], experimental, reference)));
        }

        var (chiSquare, interactionP) = ComputeInteraction(computed.Select(item => item.Stats).ToList());
        var strata = new List<ForestRow>(computed.Count);
        foreach (var (category, stats) in computed)
        {
            strata.Add(CreateRow(category, spec.Title, isOverall: false, stats, interactionP));
        }

        return new ForestDimension
        {
            Title = spec.Title,
            Strata = strata,
            InteractionChiSquare = chiSquare,
            InteractionP = interactionP,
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
            else if ((name == "AVAL" || name == "CNSR") && !column.IsNumeric)
            {
                missing.Add($"{name}（数值型）");
            }
        }

        return missing;
    }

    private static string? MatchGroup(IReadOnlyList<string> groups, string name)
    {
        foreach (var group in groups)
        {
            if (string.Equals(group, name, StringComparison.OrdinalIgnoreCase))
            {
                return group;
            }
        }

        return null;
    }

    private static ForestRow CreateRow(
        string label,
        string? dimension,
        bool isOverall,
        CrudeStats stats,
        double? interactionP = null) => new()
    {
        Label = label,
        Dimension = dimension,
        IsOverall = isOverall,
        ExperimentalEvents = stats.ExperimentalEvents,
        ExperimentalTotal = stats.ExperimentalTotal,
        ReferenceEvents = stats.ReferenceEvents,
        ReferenceTotal = stats.ReferenceTotal,
        HazardRatio = stats.HazardRatio,
        LowerLimit = stats.LowerLimit,
        UpperLimit = stats.UpperLimit,
        LogHazardRatio = stats.LogHazardRatio,
        StandardError = stats.StandardError,
        LogRankP = stats.LogRankP,
        InteractionP = interactionP,
    };

    /// <summary>
    /// Peto one-step hazard ratio: log HR = (O − E) / V with V = Σ d·(n1/n)·(n2/n)·(n−d)/(n−1) over the distinct
    /// event times, SE(log HR) = 1/√V, plus the two-sided log-rank p value (O − E)² / V on 1 degree of freedom.
    /// </summary>
    private static CrudeStats ComputeStats(IReadOnlyList<AnalysisRecord> subjects, string experimental, string reference)
    {
        var stats = new CrudeStats();
        foreach (var subject in subjects)
        {
            var isExperimental = string.Equals(subject.Group, experimental, StringComparison.OrdinalIgnoreCase);
            if (isExperimental)
            {
                stats.ExperimentalTotal++;
                if (subject.IsEvent)
                {
                    stats.ExperimentalEvents++;
                }
            }
            else if (string.Equals(subject.Group, reference, StringComparison.OrdinalIgnoreCase))
            {
                stats.ReferenceTotal++;
                if (subject.IsEvent)
                {
                    stats.ReferenceEvents++;
                }
            }
        }

        if (stats.ExperimentalTotal == 0 || stats.ReferenceTotal == 0)
        {
            return stats;
        }

        var eventTimes = subjects
            .Where(s => s.IsEvent)
            .Select(s => s.Time)
            .Distinct()
            .OrderBy(t => t)
            .ToArray();

        double observed = 0d;
        double expected = 0d;
        double variance = 0d;
        foreach (var time in eventTimes)
        {
            int atRiskExperimental = 0;
            int atRiskReference = 0;
            int eventsExperimental = 0;
            int eventsReference = 0;

            foreach (var subject in subjects)
            {
                var isExperimental = string.Equals(subject.Group, experimental, StringComparison.OrdinalIgnoreCase);
                var isReference = string.Equals(subject.Group, reference, StringComparison.OrdinalIgnoreCase);
                if (!isExperimental && !isReference)
                {
                    continue;
                }

                if (subject.Time >= time - 1e-12d)
                {
                    if (isExperimental)
                    {
                        atRiskExperimental++;
                    }
                    else
                    {
                        atRiskReference++;
                    }
                }

                if (subject.IsEvent && Math.Abs(subject.Time - time) <= 1e-12d)
                {
                    if (isExperimental)
                    {
                        eventsExperimental++;
                    }
                    else
                    {
                        eventsReference++;
                    }
                }
            }

            var events = eventsExperimental + eventsReference;
            var atRisk = atRiskExperimental + atRiskReference;
            if (events == 0 || atRisk == 0)
            {
                continue;
            }

            observed += eventsExperimental;
            var fraction = atRiskExperimental / (double)atRisk;
            expected += events * fraction;
            if (atRisk > 1)
            {
                variance += events * fraction * (1d - fraction) * ((atRisk - events) / (double)(atRisk - 1));
            }
        }

        if (!(variance > 1e-12d))
        {
            return stats;
        }

        var logHazardRatio = (observed - expected) / variance;
        var standardError = Math.Sqrt(1d / variance);
        var hazardRatio = Math.Exp(logHazardRatio);
        var lower = Math.Exp(logHazardRatio - Z95 * standardError);
        var upper = Math.Exp(logHazardRatio + Z95 * standardError);
        if (!double.IsFinite(hazardRatio) || !double.IsFinite(lower) || !double.IsFinite(upper))
        {
            return stats;
        }

        var chiSquare = (observed - expected) * (observed - expected) / variance;
        stats.LogHazardRatio = logHazardRatio;
        stats.StandardError = standardError;
        stats.HazardRatio = hazardRatio;
        stats.LowerLimit = lower;
        stats.UpperLimit = upper;
        stats.LogRankP = Math.Clamp(KmBuilder.ChiSquarePValue(chiSquare, 1), 0d, 1d);
        return stats;
    }

    /// <summary>
    /// Inverse-variance heterogeneity test across the estimable strata of one dimension:
    /// Q = Σ wᵢ(θᵢ − θ̄)² with wᵢ = 1/SEᵢ² and θ̄ = Σ wᵢθᵢ / Σ wᵢ, compared with χ² on k − 1 degrees of freedom.
    /// </summary>
    private static (double? ChiSquare, double? PValue) ComputeInteraction(IReadOnlyList<CrudeStats> strata)
    {
        var estimable = new List<(double LogHazardRatio, double Weight)>();
        foreach (var stratum in strata)
        {
            if (stratum.LogHazardRatio is { } logHr && stratum.StandardError is > 0d and { } se)
            {
                estimable.Add((logHr, 1d / (se * se)));
            }
        }

        if (estimable.Count < 2)
        {
            return (null, null);
        }

        double totalWeight = 0d;
        double weightedSum = 0d;
        foreach (var (logHr, weight) in estimable)
        {
            totalWeight += weight;
            weightedSum += weight * logHr;
        }

        if (!(totalWeight > 0d))
        {
            return (null, null);
        }

        var mean = weightedSum / totalWeight;
        double chiSquare = 0d;
        foreach (var (logHr, weight) in estimable)
        {
            var delta = logHr - mean;
            chiSquare += weight * delta * delta;
        }

        var pValue = Math.Clamp(KmBuilder.ChiSquarePValue(chiSquare, estimable.Count - 1), 0d, 1d);
        return (chiSquare, pValue);
    }

    private static string? ReadText(XptColumn column, int row)
    {
        var text = (column.IsCharacter ? column.GetString(row) : column.GetDisplay(row))?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string? MapCode(string? raw, string codeA, string labelA, string codeB, string labelB)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (value.Equals(codeA, StringComparison.OrdinalIgnoreCase))
        {
            return labelA;
        }

        if (value.Equals(codeB, StringComparison.OrdinalIgnoreCase))
        {
            return labelB;
        }

        return value;
    }

    private static string? MapRace(string? raw)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (value.Equals("ASIAN", StringComparison.OrdinalIgnoreCase))
        {
            return "亚洲人";
        }

        if (value.Equals("WHITE", StringComparison.OrdinalIgnoreCase))
        {
            return "白人";
        }

        if (value.Equals("BLACK OR AFRICAN AMERICAN", StringComparison.OrdinalIgnoreCase))
        {
            return "黑人/非裔美国人";
        }

        if (value.Equals("AMERICAN INDIAN OR ALASKA NATIVE", StringComparison.OrdinalIgnoreCase))
        {
            return "美洲印第安人/阿拉斯加原住民";
        }

        if (value.Equals("NATIVE HAWAIIAN OR OTHER PACIFIC ISLANDER", StringComparison.OrdinalIgnoreCase))
        {
            return "夏威夷原住民/其他太平洋岛民";
        }

        if (value.Equals("MULTIPLE", StringComparison.OrdinalIgnoreCase))
        {
            return "多种族";
        }

        return value;
    }

    private sealed class DimensionSpec
    {
        public required string Title { get; init; }

        public required Func<XptTable, XptColumn?> FindColumn { get; init; }

        public required Func<XptColumn, int, string?> Read { get; init; }

        public required string[] Order { get; init; }

        public bool SortAlphabetically { get; init; }
    }

    private sealed class AnalysisRecord
    {
        public required string UniqueId { get; init; }

        public required string Group { get; init; }

        public required double Time { get; init; }

        public required bool IsEvent { get; init; }

        public required int Row { get; init; }
    }

    private sealed class CrudeStats
    {
        public int ExperimentalEvents { get; set; }

        public int ExperimentalTotal { get; set; }

        public int ReferenceEvents { get; set; }

        public int ReferenceTotal { get; set; }

        public double? LogHazardRatio { get; set; }

        public double? StandardError { get; set; }

        public double? HazardRatio { get; set; }

        public double? LowerLimit { get; set; }

        public double? UpperLimit { get; set; }

        public double? LogRankP { get; set; }
    }
}
