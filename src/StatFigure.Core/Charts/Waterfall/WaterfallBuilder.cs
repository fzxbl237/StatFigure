using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Xpt;

namespace StatFigure.Core.Charts.Waterfall;

/// <summary>Turns an ADTR tumour-assessment dataset into per-subject best percent changes for a waterfall plot.</summary>
public static class WaterfallBuilder
{
    /// <summary>Variables that must exist for a waterfall plot.</summary>
    public static readonly IReadOnlyList<string> CoreColumns = ["USUBJID", "PARAMCD", "AVAL"];

    /// <summary>Columns that can supply (or derive) the percent change; at least one numeric column is required.</summary>
    public static readonly IReadOnlyList<string> ChangeColumns = ["PCHG", "CHG", "BASE"];

    /// <summary>PARAMCD of the ADRS records that hold each subject's best overall response.</summary>
    public const string BestResponseParameterCode = "BESTRESP";

    /// <summary>True when the table carries the columns needed to compute tumour percent changes.</summary>
    public static bool CanBuild(XptTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        if (table.MissingColumns(CoreColumns).Count > 0)
        {
            return false;
        }

        return table.FindColumn("AVAL") is { IsNumeric: true } && HasChangeSource(table);
    }

    /// <summary>Lists the PARAMCD values that have at least one usable post-baseline change record.</summary>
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
            var build = Build(table, new WaterfallRequest(option.Code));
            if (build.Data is { Subjects.Count: > 0 } data)
            {
                result.Add(new PoolParameterOption(data.ParameterCode, data.ParameterName, data.Subjects.Count));
            }
        }

        return result;
    }

    /// <summary>
    /// Builds the waterfall plot data for one PARAMCD value. The best (minimum) percent change is kept per subject.
    /// When <paramref name="responseTable"/> is an ADRS dataset with BESTRESP records, their AVALC values seed the
    /// bar categories; otherwise categories are derived from the RECIST thresholds.
    /// </summary>
    public static WaterfallBuildResult Build(XptTable table, WaterfallRequest request, XptTable? responseTable = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(request);

        var missing = FindMissing(table);
        if (missing.Count > 0)
        {
            return WaterfallBuildResult.Failure(
                $"瀑布图需要 ADTR 数据集（包含 USUBJID、PARAMCD、AVAL、BASE、CHG 或 PCHG），当前数据集缺少：{string.Join("、", missing)}。");
        }

        var code = request.ParamCode?.Trim() ?? string.Empty;
        if (code.Length == 0)
        {
            return WaterfallBuildResult.Failure("请选择用于瀑布图的分析参数（PARAMCD）。");
        }

        var uniqueColumn = table.FindColumn("USUBJID")!;
        var codeColumn = table.FindColumn("PARAMCD")!;
        var avalColumn = table.FindColumn("AVAL")!;
        var paramColumn = table.FindColumn("PARAM");
        var subjectIdColumn = table.FindColumn("SUBJID");
        var baseColumn = table.FindColumn("BASE");
        var chgColumn = table.FindColumn("CHG");
        var pchgColumn = table.FindColumn("PCHG");
        var ablflColumn = table.FindColumn("ABLFL");
        var visitColumn = table.FindColumn("VISIT");
        var adtColumn = table.FindColumn("ADT");
        var adyColumn = table.FindColumn("ADY");

        var groupColumn = AdtteSupport.FindGroupColumn(table, out var groupVariable, request.GroupVariable);
        var groupNumberColumn = AdtteSupport.FindGroupNumberColumn(table, groupColumn, request.GroupVariable);

        var codeUpper = code.ToUpperInvariant();
        string? firstParamText = null;
        var paramSubjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bestBySubject = new Dictionary<string, BestRecord>(StringComparer.OrdinalIgnoreCase);
        var groupOrder = new List<string>();
        var groupCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var groupNumbers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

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

            var pchg = Finite(pchgColumn, row);
            var baseRaw = Finite(baseColumn, row);
            var avalRaw = Finite(avalColumn, row);
            var chgRaw = Finite(chgColumn, row);

            // Baseline records are not post-baseline changes; the flag and an unchanged value pair both identify them.
            var isBaselineFlag = string.Equals(ablflColumn?.GetString(row)?.Trim(), "Y", StringComparison.OrdinalIgnoreCase);
            if (isBaselineFlag)
            {
                continue;
            }

            if (pchg is null && chgRaw is null && baseRaw is not null && avalRaw is not null
                && Math.Abs(avalRaw.Value - baseRaw.Value) <= 1e-6d)
            {
                continue;
            }

            double? pct = pchg;
            if (pct is null)
            {
                if (baseRaw is > 0d && chgRaw is not null)
                {
                    pct = chgRaw.Value / baseRaw.Value * 100d;
                }
                else if (baseRaw is > 0d && avalRaw is not null)
                {
                    pct = (avalRaw.Value - baseRaw.Value) / baseRaw.Value * 100d;
                }
                else if (chgRaw is not null && avalRaw is not null)
                {
                    var derivedBase = avalRaw.Value - chgRaw.Value;
                    if (derivedBase > 0d)
                    {
                        pct = chgRaw.Value / derivedBase * 100d;
                    }
                }
            }

            if (pct is null || !double.IsFinite(pct.Value))
            {
                continue;
            }

            var pctValue = pct.Value;
            var baseValue = baseRaw;
            if (baseValue is null)
            {
                if (chgRaw is not null && avalRaw is not null)
                {
                    baseValue = avalRaw.Value - chgRaw.Value;
                }
                else if (avalRaw is not null)
                {
                    var factor = 1d + pctValue / 100d;
                    if (Math.Abs(factor) > 1e-9d)
                    {
                        baseValue = avalRaw.Value / factor;
                    }
                }
                else if (chgRaw is not null)
                {
                    var ratio = pctValue / 100d;
                    if (Math.Abs(ratio) > 1e-9d)
                    {
                        baseValue = chgRaw.Value / ratio;
                    }
                }
            }

            double? bestValue = avalRaw;
            if (bestValue is null)
            {
                if (baseValue is not null && chgRaw is not null)
                {
                    bestValue = baseValue.Value + chgRaw.Value;
                }
                else if (baseValue is not null)
                {
                    bestValue = baseValue.Value * (1d + pctValue / 100d);
                }
                else if (chgRaw is not null)
                {
                    bestValue = chgRaw.Value;
                }
            }

            var baseline = baseValue ?? 0d;
            var best = bestValue ?? baseline;
            var change = chgRaw ?? best - baseline;

            var groupName = AdtteSupport.ReadGroup(groupColumn, row);
            if (string.IsNullOrEmpty(groupName))
            {
                groupName = "未分组";
            }

            if (!groupCounts.TryAdd(groupName, 0))
            {
                groupCounts[groupName]++;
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

            var subjectId = subjectIdColumn?.GetString(row)?.Trim();
            if (string.IsNullOrEmpty(subjectId))
            {
                subjectId = uniqueId;
            }

            var visit = visitColumn?.GetString(row)?.Trim();
            var date = adtColumn is null
                ? null
                : XptValueFormatter.FormatNumeric(adtColumn.GetNumber(row), adtColumn.Variable.Format);
            if (string.IsNullOrWhiteSpace(date))
            {
                date = adtColumn?.GetDisplay(row)?.Trim();
            }

            if (!bestBySubject.TryGetValue(uniqueId, out var record))
            {
                record = new BestRecord();
                bestBySubject[uniqueId] = record;
            }

            record.AssessmentCount++;
            if (record.HasValue && pctValue >= record.PercentChange)
            {
                continue;
            }

            record.HasValue = true;
            record.SubjectId = subjectId;
            record.UniqueId = uniqueId;
            record.Group = groupName;
            record.PercentChange = pctValue;
            record.Baseline = baseline;
            record.BestValue = best;
            record.Change = change;
            record.Visit = string.IsNullOrEmpty(visit) ? null : visit;
            record.Date = string.IsNullOrEmpty(date) ? null : date;
            record.StudyDay = Finite(adyColumn, row);
        }

        if (paramSubjects.Count == 0)
        {
            return WaterfallBuildResult.Failure($"PARAMCD = {codeUpper} 没有可用于瀑布图的记录。");
        }

        if (bestBySubject.Count == 0)
        {
            return WaterfallBuildResult.Failure(
                $"PARAMCD = {codeUpper} 没有基线后可评估的肿瘤变化记录（{paramSubjects.Count} 例受试者仅有基线或缺失记录）。");
        }

        var parameterName = ResolveParameterName(table, codeUpper, firstParamText);
        var groupIndexes = BuildGroupIndexes(groupOrder, groupCounts, groupNumbers, groupColumn);
        var responseMap = ReadBestResponses(responseTable);

        var matched = 0;
        var derived = 0;
        var subjects = new List<WaterfallSubject>(bestBySubject.Count);
        foreach (var record in bestBySubject.Values)
        {
            ResponseCategory category;
            var fromResponse = responseMap.TryGetValue(record.UniqueId, out category);
            if (!fromResponse)
            {
                category = DeriveCategory(record.PercentChange);
                derived++;
            }
            else
            {
                matched++;
            }

            subjects.Add(new WaterfallSubject
            {
                SubjectId = record.SubjectId,
                UniqueId = record.UniqueId,
                Group = record.Group,
                GroupIndex = groupIndexes.TryGetValue(record.Group, out var groupIndex) ? groupIndex : 0,
                PercentChange = record.PercentChange,
                Baseline = record.Baseline,
                BestValue = record.BestValue,
                Change = record.Change,
                Category = category,
                CategoryFromResponse = fromResponse,
                Visit = record.Visit,
                Date = record.Date,
                StudyDay = record.StudyDay,
                AssessmentCount = record.AssessmentCount,
            });
        }

        var sorted = subjects
            .OrderByDescending(s => s.PercentChange)
            .ThenBy(s => s.SubjectId, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var median = ComputeMedian(sorted.Select(s => s.PercentChange).ToArray());
        var data = new WaterfallPlotData
        {
            DatasetName = table.Name,
            ParameterCode = codeUpper,
            ParameterName = parameterName,
            ValueUnit = ResolveUnit(parameterName),
            GroupVariable = groupVariable,
            Subjects = sorted,
            ExcludedCount = paramSubjects.Count - sorted.Count,
            MedianPercentChange = median,
            ResponseDatasetName = matched > 0 ? responseTable?.Name : null,
            ResponseParameterCode = BestResponseParameterCode,
            ResponseMatchedCount = matched,
            ResponseDerivedCount = derived,
        };

        return WaterfallBuildResult.Success(data);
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

        if (!HasChangeSource(table))
        {
            missing.Add("BASE / CHG / PCHG");
        }

        return missing;
    }

    private static bool HasChangeSource(XptTable table)
        => ChangeColumns.Any(name => table.FindColumn(name) is { IsNumeric: true });

    internal static double? Finite(XptColumn? column, int row)
    {
        if (column is not { IsNumeric: true })
        {
            return null;
        }

        var value = column.GetNumber(row);
        return value is { } number && double.IsFinite(number) ? number : null;
    }

    internal static string ResolveParameterName(XptTable table, string code, string? firstParamText)
    {
        if (!string.IsNullOrWhiteSpace(firstParamText))
        {
            return firstParamText;
        }

        var option = PoolPlotBuilder.ListParameters(table)
            .FirstOrDefault(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrWhiteSpace(option?.Name) ? code : option!.Name;
    }

    internal static string ResolveUnit(string parameterName)
    {
        var open = parameterName.LastIndexOfAny(['(', '（']);
        var close = parameterName.LastIndexOfAny([')', '）']);
        if (open < 0 || close <= open)
        {
            return string.Empty;
        }

        var unit = parameterName[(open + 1)..close].Trim();
        return unit.Length is > 0 and <= 10 ? unit : string.Empty;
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

    internal static Dictionary<string, ResponseCategory> ReadBestResponses(XptTable? responseTable)
    {
        var result = new Dictionary<string, ResponseCategory>(StringComparer.OrdinalIgnoreCase);
        if (responseTable is null
            || responseTable.MissingColumns(["USUBJID", "PARAMCD", "AVALC"]).Count > 0)
        {
            return result;
        }

        var uniqueColumn = responseTable.FindColumn("USUBJID")!;
        var codeColumn = responseTable.FindColumn("PARAMCD")!;
        var avalcColumn = responseTable.FindColumn("AVALC")!;

        for (var row = 0; row < responseTable.RowCount; row++)
        {
            var rowCode = codeColumn.GetString(row)?.Trim();
            if (!string.Equals(rowCode, BestResponseParameterCode, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var uniqueId = uniqueColumn.GetString(row)?.Trim();
            var avalc = avalcColumn.GetString(row)?.Trim();
            if (string.IsNullOrEmpty(uniqueId) || string.IsNullOrEmpty(avalc))
            {
                continue;
            }

            result[uniqueId] = ResponseCategories.Parse(avalc);
        }

        return result;
    }

    internal static ResponseCategory DeriveCategory(double percentChange)
    {
        if (percentChange <= WaterfallThresholds.PartialResponsePercent)
        {
            return ResponseCategory.PartialResponse;
        }

        if (percentChange >= WaterfallThresholds.ProgressiveDiseasePercent)
        {
            return ResponseCategory.ProgressiveDisease;
        }

        return ResponseCategory.StableDisease;
    }

    internal static double ComputeMedian(double[] values)
    {
        if (values.Length == 0)
        {
            return 0d;
        }

        Array.Sort(values);
        return values.Length % 2 == 1
            ? values[values.Length / 2]
            : (values[values.Length / 2 - 1] + values[values.Length / 2]) / 2d;
    }

    private sealed class BestRecord
    {
        public bool HasValue { get; set; }

        public string SubjectId { get; set; } = string.Empty;

        public string UniqueId { get; set; } = string.Empty;

        public string Group { get; set; } = string.Empty;

        public double PercentChange { get; set; }

        public double Baseline { get; set; }

        public double BestValue { get; set; }

        public double Change { get; set; }

        public string? Visit { get; set; }

        public string? Date { get; set; }

        public double? StudyDay { get; set; }

        public int AssessmentCount { get; set; }
    }
}
