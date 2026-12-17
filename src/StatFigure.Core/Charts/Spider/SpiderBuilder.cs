using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Waterfall;
using StatFigure.Core.Xpt;

namespace StatFigure.Core.Charts.Spider;

/// <summary>
/// Turns an ADTR tumour-assessment dataset into per-subject longitudinal percent-change trajectories for a spider plot.
/// The baseline is kept as a point at day 0 and every post-baseline assessment is ordered by study day (ADY).
/// </summary>
public static class SpiderBuilder
{
    /// <summary>Variables that must exist for a spider plot.</summary>
    public static readonly IReadOnlyList<string> CoreColumns = ["USUBJID", "PARAMCD", "AVAL"];

    /// <summary>Columns that can supply (or derive) the percent change; at least one numeric column is required.</summary>
    public static readonly IReadOnlyList<string> ChangeColumns = ["PCHG", "CHG", "BASE"];

    /// <summary>Visit columns; at least one must exist (AVISIT is the ADaM standard, some extracts only carry VISIT).</summary>
    public static readonly IReadOnlyList<string> VisitColumns = ["AVISIT", "VISIT"];

    /// <summary>Time columns; ADY is preferred, ADT is used as fallback when ADY is missing.</summary>
    public static readonly IReadOnlyList<string> TimeColumns = ["ADY", "ADT"];

    /// <summary>PARAMCD of the ADRS records that hold each subject's best overall response.</summary>
    public const string BestResponseParameterCode = WaterfallBuilder.BestResponseParameterCode;

    private const string BaselineVisitLabel = "基线";

    /// <summary>True when the table carries the columns needed to place tumour changes over time.</summary>
    public static bool CanBuild(XptTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        if (table.MissingColumns(CoreColumns).Count > 0)
        {
            return false;
        }

        return table.FindColumn("AVAL") is { IsNumeric: true }
            && HasChangeSource(table)
            && HasVisitColumn(table)
            && HasTimeSource(table);
    }

    /// <summary>Lists the PARAMCD values that have at least one usable post-baseline trajectory.</summary>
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
            var build = Build(table, new SpiderRequest(option.Code));
            if (build.Data is { Subjects.Count: > 0 } data)
            {
                result.Add(new PoolParameterOption(data.ParameterCode, data.ParameterName, data.TotalSubjectCount));
            }
        }

        return result;
    }

    /// <summary>
    /// Builds the spider plot data for one PARAMCD value, optionally restricted to one treatment group. Each plotted
    /// subject keeps the baseline point at day 0 followed by all usable post-baseline assessments sorted by ADY. When
    /// <paramref name="responseTable"/> is an ADRS dataset with BESTRESP records, their AVALC values seed the line
    /// colours; otherwise categories are derived from the RECIST thresholds.
    /// </summary>
    public static SpiderBuildResult Build(XptTable table, SpiderRequest request, XptTable? responseTable = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(request);

        var missing = FindMissing(table);
        if (missing.Count > 0)
        {
            return SpiderBuildResult.Failure(
                $"蜘蛛图需要 ADTR 数据集（包含 USUBJID、PARAMCD、AVAL、VISIT 或 AVISIT、ADY 及 BASE、CHG 或 PCHG），当前数据集缺少：{string.Join("、", missing)}。");
        }

        var code = request.ParamCode?.Trim() ?? string.Empty;
        if (code.Length == 0)
        {
            return SpiderBuildResult.Failure("请选择用于蜘蛛图的分析参数（PARAMCD）。");
        }

        var groupFilter = string.IsNullOrWhiteSpace(request.TreatmentGroup) ? null : request.TreatmentGroup.Trim();
        var codeUpper = code.ToUpperInvariant();

        var uniqueColumn = table.FindColumn("USUBJID")!;
        var codeColumn = table.FindColumn("PARAMCD")!;
        var avalColumn = table.FindColumn("AVAL")!;
        var paramColumn = table.FindColumn("PARAM");
        var subjectIdColumn = table.FindColumn("SUBJID");
        var baseColumn = table.FindColumn("BASE");
        var chgColumn = table.FindColumn("CHG");
        var pchgColumn = table.FindColumn("PCHG");
        var ablflColumn = table.FindColumn("ABLFL");
        var avisitColumn = table.FindColumn("AVISIT");
        var visitColumn = table.FindColumn("VISIT");
        var adtColumn = table.FindColumn("ADT");
        var adyColumn = table.FindColumn("ADY");

        var groupColumn = AdtteSupport.FindGroupColumn(table, out var groupVariable, request.GroupVariable);
        var groupNumberColumn = AdtteSupport.FindGroupNumberColumn(table, groupColumn, request.GroupVariable);

        string? firstParamText = null;
        var paramSubjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var subjectRecords = new Dictionary<string, SubjectRecord>(StringComparer.OrdinalIgnoreCase);
        var groupOrder = new List<string>();
        var groupCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var groupNumbers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var sequence = 0;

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

            paramSubjects.Add(uniqueId);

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
                if (number is not null)
                {
                    groupNumbers[groupName] = number.Value;
                }
            }

            if (!subjectRecords.TryGetValue(uniqueId, out var record))
            {
                var subjectId = subjectIdColumn?.GetString(row)?.Trim();
                record = new SubjectRecord
                {
                    SubjectId = string.IsNullOrEmpty(subjectId) ? uniqueId : subjectId,
                    UniqueId = uniqueId,
                    Group = groupName,
                };
                subjectRecords[uniqueId] = record;
            }

            var date = FormatDate(adtColumn, row);
            var rawAdy = WaterfallBuilder.Finite(adyColumn, row);
            var rawAdt = WaterfallBuilder.Finite(adtColumn, row);
            if (rawAdy is not null && rawAdt is not null)
            {
                record.AdtOffset ??= rawAdt.Value - rawAdy.Value;
            }

            var pchg = WaterfallBuilder.Finite(pchgColumn, row);
            var baseRaw = WaterfallBuilder.Finite(baseColumn, row);
            var avalRaw = WaterfallBuilder.Finite(avalColumn, row);
            var chgRaw = WaterfallBuilder.Finite(chgColumn, row);

            // Baseline records are not post-baseline changes; the flag and an unchanged value pair both identify them.
            var isBaselineFlag = string.Equals(ablflColumn?.GetString(row)?.Trim(), "Y", StringComparison.OrdinalIgnoreCase);
            if (isBaselineFlag)
            {
                record.BaselineValue ??= avalRaw ?? baseRaw;
                if (record.BaselineDate is null && !string.IsNullOrEmpty(date))
                {
                    record.BaselineDate = date;
                }

                continue;
            }

            if (pchg is null && chgRaw is null && baseRaw is not null && avalRaw is not null
                && Math.Abs(avalRaw.Value - baseRaw.Value) <= 1e-6d)
            {
                record.BaselineValue ??= baseRaw;
                if (record.BaselineDate is null && !string.IsNullOrEmpty(date))
                {
                    record.BaselineDate = date;
                }

                continue;
            }

            var pct = ComputePercent(pchg, baseRaw, avalRaw, chgRaw);
            if (pct is null || !double.IsFinite(pct.Value))
            {
                continue;
            }

            var pctValue = pct.Value;
            var baseValue = ResolveBaseline(baseRaw, avalRaw, chgRaw, pctValue);
            var value = ResolveValue(avalRaw, baseValue, chgRaw, pctValue);
            if (value is null || !double.IsFinite(value.Value))
            {
                continue;
            }

            record.BaselineValue ??= baseValue;
            var visit = FirstText(avisitColumn, row, visitColumn) ?? $"评估 {record.Visits.Count + 1}";

            record.Visits.Add(new VisitRecord
            {
                Visit = visit,
                RawAdy = rawAdy,
                RawAdt = rawAdt,
                PercentChange = pctValue,
                Value = value.Value,
                Change = chgRaw,
                BaseValue = baseValue,
                Date = string.IsNullOrEmpty(date) ? null : date,
                Sequence = sequence++,
            });
        }

        if (paramSubjects.Count == 0)
        {
            return SpiderBuildResult.Failure($"PARAMCD = {codeUpper} 没有可用于蜘蛛图的记录。");
        }

        var finalized = new List<FinalizedSubject>();
        foreach (var record in subjectRecords.Values)
        {
            var visits = new List<FinalizedVisit>();
            foreach (var visit in record.Visits)
            {
                var time = ResolveTime(visit, record.AdtOffset);
                if (time is null || !double.IsFinite(time.Value))
                {
                    continue;
                }

                visits.Add(new FinalizedVisit(
                    time.Value,
                    visit.PercentChange,
                    visit.Value,
                    visit.Change,
                    visit.BaseValue,
                    visit.Visit,
                    visit.Date,
                    visit.RawAdy,
                    visit.Sequence));
            }

            if (visits.Count == 0)
            {
                continue;
            }

            visits.Sort(static (left, right) =>
            {
                var compare = left.TimeDays.CompareTo(right.TimeDays);
                return compare != 0 ? compare : left.Sequence.CompareTo(right.Sequence);
            });
            finalized.Add(new FinalizedSubject(record, visits));
        }

        if (finalized.Count == 0)
        {
            return SpiderBuildResult.Failure(
                $"PARAMCD = {codeUpper} 没有基线后可评估的肿瘤变化轨迹（{paramSubjects.Count} 例受试者仅有基线或缺失时间记录）。");
        }

        var groupIndexes = BuildGroupIndexes(groupOrder, groupCounts, groupNumbers, groupColumn);
        var responseMap = WaterfallBuilder.ReadBestResponses(responseTable);
        var parameterName = WaterfallBuilder.ResolveParameterName(table, codeUpper, firstParamText);

        var matched = 0;
        var derived = 0;
        var subjects = new List<SpiderSubject>();
        foreach (var (record, visits) in finalized)
        {
            if (groupFilter is not null && !string.Equals(record.Group, groupFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var baseline = ResolveSubjectBaseline(record, visits);
            var points = new List<SpiderVisitPoint>(visits.Count + 1)
            {
                new()
                {
                    Visit = BaselineVisitLabel,
                    TimeDays = 0d,
                    PercentChange = 0d,
                    Value = baseline,
                    Baseline = baseline,
                    Change = 0d,
                    Date = record.BaselineDate,
                    StudyDay = null,
                    IsBaseline = true,
                },
            };

            FinalizedVisit? best = null;
            foreach (var visit in visits)
            {
                points.Add(new SpiderVisitPoint
                {
                    Visit = visit.Visit,
                    TimeDays = visit.TimeDays,
                    PercentChange = visit.PercentChange,
                    Value = visit.Value,
                    Baseline = baseline,
                    Change = visit.Change ?? visit.Value - baseline,
                    Date = visit.Date,
                    StudyDay = visit.RawAdy,
                    IsBaseline = false,
                });

                if (best is null || visit.PercentChange < best.PercentChange)
                {
                    best = visit;
                }
            }

            var bestVisit = best!;
            ResponseCategory category;
            var fromResponse = responseMap.TryGetValue(record.UniqueId, out category);
            if (fromResponse)
            {
                matched++;
            }
            else
            {
                category = WaterfallBuilder.DeriveCategory(bestVisit.PercentChange);
                derived++;
            }

            subjects.Add(new SpiderSubject
            {
                SubjectId = record.SubjectId,
                UniqueId = record.UniqueId,
                Group = record.Group,
                GroupIndex = groupIndexes.TryGetValue(record.Group, out var groupIndex) ? groupIndex : 0,
                Points = points,
                Category = category,
                CategoryFromResponse = fromResponse,
                Baseline = baseline,
                BestPercentChange = bestVisit.PercentChange,
                BestVisit = bestVisit.Visit,
                BestTimeDays = bestVisit.TimeDays,
                AssessmentCount = visits.Count,
            });
        }

        if (groupFilter is not null && subjects.Count == 0)
        {
            return SpiderBuildResult.Failure($"治疗组 {groupFilter} 在 PARAMCD = {codeUpper} 下没有可评估的受试者。");
        }

        var sorted = subjects
            .OrderBy(s => s.GroupIndex)
            .ThenBy(s => s.SubjectId, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var median = WaterfallBuilder.ComputeMedian(sorted.Select(s => s.BestPercentChange).ToArray());

        var data = new SpiderPlotData
        {
            DatasetName = table.Name,
            ParameterCode = codeUpper,
            ParameterName = parameterName,
            ValueUnit = WaterfallBuilder.ResolveUnit(parameterName),
            GroupVariable = groupVariable,
            Subjects = sorted,
            Groups = groupOrder,
            GroupFilter = groupFilter,
            TotalSubjectCount = finalized.Count,
            ExcludedCount = paramSubjects.Count - finalized.Count,
            MedianBestPercentChange = median,
            ResponseDatasetName = matched > 0 ? responseTable?.Name : null,
            ResponseParameterCode = BestResponseParameterCode,
            ResponseMatchedCount = matched,
            ResponseDerivedCount = derived,
        };

        return SpiderBuildResult.Success(data);
    }

    private static List<string> FindMissing(XptTable table)
    {
        var missing = new List<string>();
        foreach (var name in CoreColumns)
        {
            if (table.FindColumn(name) is null)
            {
                missing.Add(name);
            }
        }

        if (table.FindColumn("AVAL") is { IsNumeric: false })
        {
            missing.Add("AVAL（数值型）");
        }

        if (!HasVisitColumn(table))
        {
            missing.Add("VISIT / AVISIT");
        }

        if (!HasTimeSource(table))
        {
            missing.Add("ADY / ADT");
        }

        if (!HasChangeSource(table))
        {
            missing.Add("BASE / CHG / PCHG");
        }

        return missing;
    }

    private static bool HasChangeSource(XptTable table)
        => ChangeColumns.Any(name => table.FindColumn(name) is { IsNumeric: true });

    private static bool HasVisitColumn(XptTable table)
        => VisitColumns.Any(name => table.FindColumn(name) is { IsNumeric: false });

    private static bool HasTimeSource(XptTable table)
        => TimeColumns.Any(name => table.FindColumn(name) is { IsNumeric: true });

    private static string? FirstText(XptColumn? primary, int row, XptColumn? fallback)
    {
        var text = primary?.GetString(row)?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            text = fallback?.GetString(row)?.Trim();
        }

        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string? FormatDate(XptColumn? adtColumn, int row)
    {
        if (adtColumn is null)
        {
            return null;
        }

        var date = XptValueFormatter.FormatNumeric(adtColumn.GetNumber(row), adtColumn.Variable.Format);
        if (string.IsNullOrWhiteSpace(date))
        {
            date = adtColumn.GetDisplay(row)?.Trim();
        }

        return string.IsNullOrWhiteSpace(date) ? null : date;
    }

    private static double? ComputePercent(double? pchg, double? baseRaw, double? avalRaw, double? chgRaw)
    {
        if (pchg is not null)
        {
            return pchg;
        }

        if (baseRaw is > 0d && chgRaw is not null)
        {
            return chgRaw.Value / baseRaw.Value * 100d;
        }

        if (baseRaw is > 0d && avalRaw is not null)
        {
            return (avalRaw.Value - baseRaw.Value) / baseRaw.Value * 100d;
        }

        if (chgRaw is not null && avalRaw is not null)
        {
            var derivedBase = avalRaw.Value - chgRaw.Value;
            if (derivedBase > 0d)
            {
                return chgRaw.Value / derivedBase * 100d;
            }
        }

        return null;
    }

    private static double? ResolveBaseline(double? baseRaw, double? avalRaw, double? chgRaw, double pct)
    {
        if (baseRaw is not null)
        {
            return baseRaw;
        }

        if (avalRaw is not null && chgRaw is not null)
        {
            return avalRaw.Value - chgRaw.Value;
        }

        if (avalRaw is not null)
        {
            var factor = 1d + pct / 100d;
            if (Math.Abs(factor) > 1e-9d)
            {
                return avalRaw.Value / factor;
            }
        }

        if (chgRaw is not null)
        {
            var ratio = pct / 100d;
            if (Math.Abs(ratio) > 1e-9d)
            {
                return chgRaw.Value / ratio;
            }
        }

        return null;
    }

    private static double? ResolveValue(double? avalRaw, double? baseValue, double? chgRaw, double pct)
    {
        if (avalRaw is not null)
        {
            return avalRaw;
        }

        if (baseValue is not null && chgRaw is not null)
        {
            return baseValue.Value + chgRaw.Value;
        }

        if (baseValue is not null)
        {
            return baseValue.Value * (1d + pct / 100d);
        }

        return chgRaw;
    }

    private static double? ResolveTime(VisitRecord visit, double? adtOffset)
    {
        if (visit.RawAdy is not null)
        {
            return visit.RawAdy;
        }

        if (visit.RawAdt is not null && adtOffset is not null)
        {
            return visit.RawAdt.Value - adtOffset.Value;
        }

        return null;
    }

    private static double ResolveSubjectBaseline(SubjectRecord record, List<FinalizedVisit> visits)
    {
        if (record.BaselineValue is { } baseline)
        {
            return baseline;
        }

        foreach (var visit in visits)
        {
            if (visit.BaseValue is { } baseValue)
            {
                return baseValue;
            }
        }

        var first = visits[0];
        var factor = 1d + first.PercentChange / 100d;
        if (Math.Abs(factor) > 1e-9d)
        {
            return first.Value / factor;
        }

        return first.Value - (first.Change ?? 0d);
    }

    private static Dictionary<string, int> BuildGroupIndexes(
        List<string> groupOrder,
        Dictionary<string, int> groupCounts,
        Dictionary<string, double> groupNumbers,
        XptColumn? groupColumn)
    {
        AdtteSupport.OrderGroups(groupOrder, groupCounts, groupNumbers, groupColumn);
        var indexes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < groupOrder.Count; i++)
        {
            indexes[groupOrder[i]] = i;
        }

        return indexes;
    }

    private sealed class SubjectRecord
    {
        public required string SubjectId { get; init; }

        public required string UniqueId { get; init; }

        public required string Group { get; init; }

        public double? BaselineValue { get; set; }

        public string? BaselineDate { get; set; }

        public double? AdtOffset { get; set; }

        public List<VisitRecord> Visits { get; } = [];
    }

    private sealed class VisitRecord
    {
        public required string Visit { get; init; }

        public double? RawAdy { get; init; }

        public double? RawAdt { get; init; }

        public required double PercentChange { get; init; }

        public required double Value { get; init; }

        public double? Change { get; init; }

        public double? BaseValue { get; init; }

        public string? Date { get; init; }

        public int Sequence { get; init; }
    }

    private sealed record FinalizedVisit(
        double TimeDays,
        double PercentChange,
        double Value,
        double? Change,
        double? BaseValue,
        string Visit,
        string? Date,
        double? RawAdy,
        int Sequence);

    private sealed record FinalizedSubject(SubjectRecord Record, List<FinalizedVisit> Visits);
}
