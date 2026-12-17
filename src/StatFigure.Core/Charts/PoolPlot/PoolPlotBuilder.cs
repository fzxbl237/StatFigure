using StatFigure.Core.Xpt;

namespace StatFigure.Core.Charts.PoolPlot;

/// <summary>Turns an ADaM time-to-event dataset into the ordered subject lanes of a pool plot.</summary>
public static class PoolPlotBuilder
{
    /// <summary>Variables that must exist for a pool plot.</summary>
    public static readonly IReadOnlyList<string> RequiredColumns = ["USUBJID", "PARAMCD", "AVAL", "CNSR"];

    /// <summary>True when the table carries the variables a pool plot needs.</summary>
    public static bool CanBuild(XptTable table) => table.HasColumns("USUBJID", "PARAMCD", "AVAL", "CNSR");

    /// <summary>Columns the ADRS marker source needs besides a numeric date (ADT) or study day (ADY).</summary>
    public static readonly IReadOnlyList<string> MarkerColumns = ["USUBJID", "PARAMCD", "AVALC"];

    /// <summary>Days per month used by ADaM time-to-event AVAL values (365.25 / 12).</summary>
    public const double DaysPerMonth = 30.4375d;

    /// <summary>True when the table can supply OVRLRESP response markers (needs USUBJID, PARAMCD, AVALC and ADT or ADY).</summary>
    public static bool CanProvideMarkers(XptTable? table)
    {
        if (table is null || table.MissingColumns(MarkerColumns).Count > 0)
        {
            return false;
        }

        var hasAdt = table.FindColumn("ADT") is { IsNumeric: true };
        var hasAdy = table.FindColumn("ADY") is { IsNumeric: true };
        return hasAdt || hasAdy;
    }

    /// <summary>True when the table is an ADRS-like dataset that actually contains OVRLRESP records.</summary>
    public static bool IsResponseDataset(XptTable? table)
    {
        if (!CanProvideMarkers(table))
        {
            return false;
        }

        var codeColumn = table!.FindColumn("PARAMCD")!;
        for (var row = 0; row < table.RowCount; row++)
        {
            if (string.Equals(codeColumn.GetString(row)?.Trim(), ResponseCategories.ParameterCode, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Lists the PARAMCD values present in the dataset, in order of first appearance.</summary>
    public static IReadOnlyList<PoolParameterOption> ListParameters(XptTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        var codeColumn = table.FindColumn("PARAMCD");
        if (codeColumn is null)
        {
            return [];
        }

        var paramColumn = table.FindColumn("PARAM");
        var order = new List<string>();
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        for (var row = 0; row < table.RowCount; row++)
        {
            var code = codeColumn.GetString(row)?.Trim();
            if (string.IsNullOrEmpty(code))
            {
                continue;
            }

            if (!counts.TryAdd(code, 0))
            {
                counts[code]++;
                continue;
            }

            order.Add(code);
            counts[code] = 1;
            names[code] = paramColumn?.GetString(row)?.Trim();
        }

        var options = new List<PoolParameterOption>(order.Count);
        foreach (var code in order)
        {
            var name = names[code];
            options.Add(new PoolParameterOption(code, string.IsNullOrEmpty(name) ? code : name, counts[code]));
        }

        return options;
    }

    /// <summary>Builds the pool plot data for one PARAMCD value.</summary>
    public static PoolPlotBuildResult Build(XptTable table, PoolPlotRequest request)
        => Build(table, request, null);

    /// <summary>
    /// Builds the pool plot data for one PARAMCD value and, when <paramref name="responseTable"/> is an ADRS dataset,
    /// overlays its OVRLRESP assessments as markers on the subject bars.
    /// </summary>
    public static PoolPlotBuildResult Build(XptTable table, PoolPlotRequest request, XptTable? responseTable)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(request);

        var missing = table.MissingColumns(RequiredColumns);
        if (missing.Count > 0)
        {
            return PoolPlotBuildResult.Failure(
                $"泳池图需要 ADTTE 数据集（包含 {string.Join("、", RequiredColumns)}），当前数据集缺少：{string.Join("、", missing)}。");
        }

        var uniqueColumn = table.FindColumn("USUBJID")!;
        var codeColumn = table.FindColumn("PARAMCD")!;
        var avalColumn = table.FindColumn("AVAL")!;
        var cnsrColumn = table.FindColumn("CNSR")!;
        var paramColumn = table.FindColumn("PARAM");
        var subjectIdColumn = table.FindColumn("SUBJID");
        var eventDescColumn = table.FindColumn("EVNTDESC");
        var startColumn = table.FindColumn("STARTDT");
        var analysisDateColumn = table.FindColumn("ADT");

        var groupColumn = AdtteSupport.FindGroupColumn(table, out var groupVariable, request.GroupVariable);
        var groupNumberColumn = AdtteSupport.FindGroupNumberColumn(table, groupColumn, request.GroupVariable);

        var code = request.ParamCode.Trim();
        var parameterName = code;
        string? firstParamText = null;
        var rows = new List<Row>(table.RowCount);
        var groupOrder = new List<string>();
        var groupCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var groupNumbers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var excluded = 0;

        for (var row = 0; row < table.RowCount; row++)
        {
            var rowCode = codeColumn.GetString(row)?.Trim();
            if (!string.Equals(rowCode, code, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            firstParamText ??= paramColumn?.GetString(row)?.Trim();
            var duration = avalColumn.GetNumber(row);
            if (duration is null || double.IsNaN(duration.Value) || double.IsInfinity(duration.Value))
            {
                excluded++;
                continue;
            }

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

            var uniqueId = uniqueColumn.GetString(row)?.Trim();
            if (string.IsNullOrEmpty(uniqueId))
            {
                uniqueId = $"ROW-{row + 1}";
            }

            var subjectId = subjectIdColumn?.GetString(row)?.Trim();
            if (string.IsNullOrEmpty(subjectId))
            {
                subjectId = uniqueId;
            }

            // CNSR = 1 means censored; 0 (or a missing flag) is treated as an event.
            var censorFlag = cnsrColumn.GetNumber(row);
            var isCensored = censorFlag is not null && Math.Abs(censorFlag.Value - 1d) < 1e-9;

            rows.Add(new Row(
                subjectId,
                uniqueId,
                groupName,
                duration.Value,
                isCensored,
                eventDescColumn?.GetString(row)?.Trim(),
                XptValueFormatter.FormatNumeric(startColumn?.GetNumber(row), startColumn?.Variable.Format),
                XptValueFormatter.FormatNumeric(analysisDateColumn?.GetNumber(row), analysisDateColumn?.Variable.Format),
                startColumn is { IsNumeric: true } ? startColumn.GetNumber(row) : null));
        }

        if (string.IsNullOrEmpty(firstParamText))
        {
            var option = ListParameters(table).FirstOrDefault(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));
            firstParamText = option?.Name;
        }

        parameterName = string.IsNullOrEmpty(firstParamText) ? code : firstParamText!;

        if (rows.Count == 0)
        {
            var reason = excluded > 0 ? $"（{excluded} 条记录的 AVAL 缺失）" : string.Empty;
            return PoolPlotBuildResult.Failure($"PARAMCD = {code} 没有可用于泳池图的记录{reason}。");
        }

        // Legend order: numeric treatment order when available, otherwise first appearance.
        AdtteSupport.OrderGroups(groupOrder, groupCounts, groupNumbers, groupColumn);

        var groups = new List<PoolPlotGroup>(groupOrder.Count);
        var groupIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < groupOrder.Count; i++)
        {
            var name = groupOrder[i];
            groups.Add(new PoolPlotGroup(name, groupCounts[name], i));
            groupIndex[name] = i;
        }

        var timeUnit = AdtteSupport.ResolveTimeUnit(parameterName);
        var markersBySubject = BuildMarkers(responseTable, rows, DaysToUnit(timeUnit));

        var subjects = rows
            .Select(r => new PoolPlotSubject
            {
                SubjectId = r.SubjectId,
                UniqueId = r.UniqueId,
                Group = r.Group,
                GroupIndex = groupIndex[r.Group],
                Duration = r.Duration,
                IsCensored = r.IsCensored,
                EventDescription = r.EventDescription,
                StartDate = r.StartDate,
                EndDate = r.EndDate,
                Markers = markersBySubject.TryGetValue(r.UniqueId, out var markers) ? markers : [],
            })
            .ToList();

        Sort(subjects, request.SortOrder);

        var markerCount = 0;
        var markerCategories = new HashSet<ResponseCategory>();
        foreach (var subject in subjects)
        {
            foreach (var marker in subject.Markers)
            {
                markerCount++;
                markerCategories.Add(marker.Category);
            }
        }

        var durations = subjects.Select(s => s.Duration).OrderBy(v => v).ToArray();
        var median = durations.Length % 2 == 1
            ? durations[durations.Length / 2]
            : (durations[durations.Length / 2 - 1] + durations[durations.Length / 2]) / 2d;

        var data = new PoolPlotData
        {
            DatasetName = table.Name,
            ParameterCode = code.ToUpperInvariant(),
            ParameterName = parameterName,
            TimeUnit = timeUnit,
            GroupVariable = groupVariable,
            Groups = groups,
            Subjects = subjects,
            EventCount = subjects.Count(s => !s.IsCensored),
            CensoredCount = subjects.Count(s => s.IsCensored),
            ExcludedCount = excluded,
            MinDuration = durations[0],
            MaxDuration = durations[^1],
            MedianDuration = median,
            MarkerDatasetName = markerCount > 0 ? responseTable?.Name : null,
            MarkerParameterCode = ResponseCategories.ParameterCode,
            MarkerCount = markerCount,
            MarkerCategories = Enum.GetValues<ResponseCategory>().Where(markerCategories.Contains).ToArray(),
        };

        return PoolPlotBuildResult.Success(data);
    }

    /// <summary>Converts a day count to the time unit of the pool plot's duration axis.</summary>
    private static double DaysToUnit(string timeUnit) => timeUnit switch
    {
        "天" => 1d,
        "周" => 1d / 7d,
        "年" => 1d / 365.25d,
        _ => 1d / DaysPerMonth,
    };

    /// <summary>
    /// Reads the OVRLRESP records of an ADRS dataset and places them on each subject's bar. The marker time is measured
    /// from the subject's ADTTE STARTDT (the bar's origin) so it aligns with OS, PFS and DOR alike.
    /// </summary>
    private static Dictionary<string, List<PoolPlotMarker>> BuildMarkers(
        XptTable? responseTable,
        List<Row> rows,
        double daysToUnit)
    {
        var result = new Dictionary<string, List<PoolPlotMarker>>(StringComparer.OrdinalIgnoreCase);
        if (!CanProvideMarkers(responseTable))
        {
            return result;
        }

        var table = responseTable!;
        var uniqueColumn = table.FindColumn("USUBJID")!;
        var codeColumn = table.FindColumn("PARAMCD")!;
        var avalcColumn = table.FindColumn("AVALC")!;
        var adtColumn = table.FindColumn("ADT");
        var adyColumn = table.FindColumn("ADY");
        var visitColumn = table.FindColumn("VISIT");

        var rowsBySubject = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            rowsBySubject.TryAdd(row.UniqueId, row);
        }

        var hasAdt = adtColumn is { IsNumeric: true };
        var hasAdy = adyColumn is { IsNumeric: true };

        for (var row = 0; row < table.RowCount; row++)
        {
            var rowCode = codeColumn.GetString(row)?.Trim();
            if (!string.Equals(rowCode, ResponseCategories.ParameterCode, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var uniqueId = uniqueColumn.GetString(row)?.Trim();
            if (string.IsNullOrEmpty(uniqueId) || !rowsBySubject.TryGetValue(uniqueId, out var subjectRow))
            {
                continue;
            }

            var avalc = avalcColumn.GetString(row)?.Trim();
            if (string.IsNullOrEmpty(avalc))
            {
                continue;
            }

            double? days = null;
            if (hasAdt && subjectRow.StartDay is { } startDay && adtColumn!.GetNumber(row) is { } adt)
            {
                // ADaM day counts are inclusive: ADY = ADT - TRTSDT + 1.
                days = adt - startDay + 1d;
            }
            else if (hasAdy && adyColumn!.GetNumber(row) is { } ady)
            {
                days = ady;
            }

            if (days is null)
            {
                continue;
            }

            var time = days.Value * daysToUnit;
            if (time < -1e-6 || time > subjectRow.Duration + 1e-6)
            {
                // Assessments outside the subject's bar (for example after the PFS event) are not drawn.
                continue;
            }

            var date = adtColumn?.GetDisplay(row)?.Trim();
            var visit = visitColumn?.GetString(row)?.Trim();
            var marker = new PoolPlotMarker
            {
                Time = Math.Max(0d, time),
                Code = avalc.ToUpperInvariant(),
                Category = ResponseCategories.Parse(avalc),
                Visit = string.IsNullOrEmpty(visit) ? null : visit,
                Date = string.IsNullOrEmpty(date) ? null : date,
            };

            if (!result.TryGetValue(uniqueId, out var list))
            {
                list = [];
                result[uniqueId] = list;
            }

            list.Add(marker);
        }

        foreach (var list in result.Values)
        {
            list.Sort((a, b) =>
            {
                var compare = a.Time.CompareTo(b.Time);
                return compare != 0 ? compare : string.Compare(a.Code, b.Code, StringComparison.Ordinal);
            });
        }

        return result;
    }

    private static void Sort(List<PoolPlotSubject> subjects, PoolPlotSortOrder order)
    {
        IOrderedEnumerable<PoolPlotSubject> sorted = order switch
        {
            PoolPlotSortOrder.DurationAscending => subjects
                .OrderBy(s => s.Duration)
                .ThenBy(s => s.SubjectId, StringComparer.OrdinalIgnoreCase),
            PoolPlotSortOrder.GroupThenDuration => subjects
                .OrderBy(s => s.GroupIndex)
                .ThenByDescending(s => s.Duration)
                .ThenBy(s => s.SubjectId, StringComparer.OrdinalIgnoreCase),
            _ => subjects
                .OrderByDescending(s => s.Duration)
                .ThenBy(s => s.SubjectId, StringComparer.OrdinalIgnoreCase),
        };

        var result = sorted.ToList();
        subjects.Clear();
        subjects.AddRange(result);
    }

    private sealed record Row(
        string SubjectId,
        string UniqueId,
        string Group,
        double Duration,
        bool IsCensored,
        string? EventDescription,
        string? StartDate,
        string? EndDate,
        double? StartDay);
}
