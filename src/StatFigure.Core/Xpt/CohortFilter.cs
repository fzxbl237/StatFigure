using System.Globalization;

namespace StatFigure.Core.Xpt;

/// <summary>Comparison used by one cohort filter condition (Excel-style column filter operators).</summary>
public enum FilterOperator
{
    Equals,
    NotEquals,
    Contains,
    NotContains,
    In,
    NotIn,
    GreaterThan,
    GreaterOrEqual,
    LessThan,
    LessOrEqual,
    Between,
    IsMissing,
    IsNotMissing,
}

/// <summary>One Excel-style condition on a single column, for example SEX In [F] or AGE Between 40 and 65.</summary>
public sealed record CohortCondition
{
    /// <summary>Column (variable) name the condition applies to.</summary>
    public required string Variable { get; init; }

    public FilterOperator Operator { get; init; }

    /// <summary>Primary comparison value for unary/text/numeric operators.</summary>
    public string? Value { get; init; }

    /// <summary>Upper bound for <see cref="FilterOperator.Between"/>.</summary>
    public string? Value2 { get; init; }

    /// <summary>Candidate values for <see cref="FilterOperator.In"/> and <see cref="FilterOperator.NotIn"/>.</summary>
    public IReadOnlyList<string>? Values { get; init; }

    /// <summary>Condition comparing a column to one value.</summary>
    public static CohortCondition Compare(string variable, FilterOperator op, string? value = null)
        => new() { Variable = variable, Operator = op, Value = value };

    /// <summary>Inclusive numeric range condition.</summary>
    public static CohortCondition Range(string variable, string low, string high)
        => new() { Variable = variable, Operator = FilterOperator.Between, Value = low, Value2 = high };

    /// <summary>Condition matching any of the listed values.</summary>
    public static CohortCondition IsIn(string variable, IEnumerable<string> values)
        => new() { Variable = variable, Operator = FilterOperator.In, Values = values.ToList() };

    /// <summary>Condition excluding all listed values.</summary>
    public static CohortCondition IsNotIn(string variable, IEnumerable<string> values)
        => new() { Variable = variable, Operator = FilterOperator.NotIn, Values = values.ToList() };

    /// <summary>Condition matching missing (blank) values.</summary>
    public static CohortCondition IsBlank(string variable)
        => new() { Variable = variable, Operator = FilterOperator.IsMissing };

    /// <summary>Condition matching non-missing values.</summary>
    public static CohortCondition IsNotBlank(string variable)
        => new() { Variable = variable, Operator = FilterOperator.IsNotMissing };
}

/// <summary>Tables after applying a <see cref="CohortFilter"/>, plus row and subject counts of the primary table.</summary>
public sealed class CohortSelection
{
    /// <summary>Filtered tables aligned with the input list (same table instance when nothing was removed).</summary>
    public required IReadOnlyList<XptTable?> Tables { get; init; }

    /// <summary>Rows of the primary table before filtering.</summary>
    public required int TotalRows { get; init; }

    /// <summary>Rows of the primary table after filtering.</summary>
    public required int MatchedRows { get; init; }

    /// <summary>Distinct USUBJID values of the primary table before filtering (row count when no USUBJID).</summary>
    public required int TotalSubjects { get; init; }

    /// <summary>Distinct USUBJID values of the primary table after filtering.</summary>
    public required int MatchedSubjects { get; init; }

    /// <summary>True when at least one condition restricted the rows.</summary>
    public required bool IsFiltered { get; init; }

    public XptTable? Primary => Tables.Count > 0 ? Tables[0] : null;
}

/// <summary>
/// A set of AND-combined column conditions that filters an analysis population the way Excel's AutoFilter does.
/// Conditions are resolved against the first table that contains the referenced column (primary first, then ADSL /
/// ADTR / ADRS); tables that share USUBJID keep the same subjects so every chart is rebuilt on the same population.
/// </summary>
public sealed class CohortFilter
{
    private readonly List<CohortCondition> _conditions = [];

    /// <summary>Active conditions, combined with AND.</summary>
    public IReadOnlyList<CohortCondition> Conditions => _conditions;

    public bool IsEmpty => _conditions.Count == 0;

    public CohortFilter Add(CohortCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        _conditions.Add(condition);
        return this;
    }

    public bool Remove(CohortCondition condition) => _conditions.Remove(condition);

    public void Clear() => _conditions.Clear();

    /// <summary>Row indices of <paramref name="table"/> that satisfy every condition whose column exists in it.</summary>
    public IReadOnlyList<int> Evaluate(XptTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        var resolved = new List<(XptColumn Column, CohortCondition Condition)>();
        foreach (var condition in _conditions)
        {
            var column = table.FindColumn(condition.Variable);
            if (column is not null)
            {
                resolved.Add((column, condition));
            }
        }

        var rows = new List<int>(table.RowCount);
        for (var row = 0; row < table.RowCount; row++)
        {
            var matches = true;
            foreach (var (column, condition) in resolved)
            {
                if (!Matches(column, row, condition))
                {
                    matches = false;
                    break;
                }
            }

            if (matches)
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    /// <summary>
    /// Applies the conditions to a list of tables (the primary table first). Conditions are evaluated on the first
    /// table that has the referenced column; the matching USUBJID set is then used to filter every table so related
    /// datasets (ADSL subgroups, ADRS responses, ADTR waterfall source) stay aligned with the primary population.
    /// </summary>
    public CohortSelection Apply(IReadOnlyList<XptTable?> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);

        var primary = tables.Count > 0 ? tables[0] : null;
        if (primary is null)
        {
            return new CohortSelection
            {
                Tables = tables,
                TotalRows = 0,
                MatchedRows = 0,
                TotalSubjects = 0,
                MatchedSubjects = 0,
                IsFiltered = false,
            };
        }

        var totalSubjects = CountSubjects(primary);
        if (_conditions.Count == 0)
        {
            return Unchanged(tables, primary, totalSubjects, filtered: false);
        }

        HashSet<string>? allowedIds = null;
        var directRows = new Dictionary<XptTable, HashSet<int>>();
        var resolvedAny = false;

        foreach (var condition in _conditions)
        {
            XptTable? owner = null;
            XptColumn? column = null;
            for (var i = 0; i < tables.Count; i++)
            {
                var candidate = tables[i];
                if (candidate is null)
                {
                    continue;
                }

                var found = candidate.FindColumn(condition.Variable);
                if (found is not null)
                {
                    owner = candidate;
                    column = found;
                    break;
                }
            }

            if (owner is null || column is null)
            {
                continue;
            }

            resolvedAny = true;
            var uid = owner.FindColumn("USUBJID");
            var hasUid = uid is { IsCharacter: true };
            var matchedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var matchedRows = new HashSet<int>();
            for (var row = 0; row < owner.RowCount; row++)
            {
                if (!Matches(column, row, condition))
                {
                    continue;
                }

                if (hasUid)
                {
                    var id = uid!.GetString(row)?.Trim();
                    if (!string.IsNullOrEmpty(id))
                    {
                        matchedIds.Add(id);
                    }
                }
                else
                {
                    matchedRows.Add(row);
                }
            }

            if (hasUid)
            {
                if (allowedIds is null)
                {
                    allowedIds = matchedIds;
                }
                else
                {
                    allowedIds.IntersectWith(matchedIds);
                }
            }
            else if (directRows.TryGetValue(owner, out var existing))
            {
                existing.IntersectWith(matchedRows);
            }
            else
            {
                directRows[owner] = matchedRows;
            }
        }

        if (!resolvedAny)
        {
            return Unchanged(tables, primary, totalSubjects, filtered: false);
        }

        var results = new XptTable?[tables.Count];
        for (var i = 0; i < tables.Count; i++)
        {
            var table = tables[i];
            if (table is null)
            {
                continue;
            }

            var hasDirect = directRows.TryGetValue(table, out var directSet);
            var uid = table.FindColumn("USUBJID");
            var useIds = allowedIds is not null && uid is { IsCharacter: true };
            if (!useIds && !hasDirect)
            {
                // A table without USUBJID cannot be related to the filtered population; keep it untouched.
                results[i] = table;
                continue;
            }

            var keep = new List<int>(table.RowCount);
            for (var row = 0; row < table.RowCount; row++)
            {
                if (useIds)
                {
                    var id = uid!.GetString(row)?.Trim();
                    if (string.IsNullOrEmpty(id) || !allowedIds!.Contains(id))
                    {
                        continue;
                    }
                }

                if (hasDirect && !directSet!.Contains(row))
                {
                    continue;
                }

                keep.Add(row);
            }

            results[i] = keep.Count == table.RowCount ? table : table.SelectRows(keep);
        }

        var filteredPrimary = results[0] ?? primary;
        return new CohortSelection
        {
            Tables = results,
            TotalRows = primary.RowCount,
            MatchedRows = filteredPrimary.RowCount,
            TotalSubjects = totalSubjects,
            MatchedSubjects = CountSubjects(filteredPrimary),
            IsFiltered = true,
        };
    }

    /// <summary>Evaluates one condition against one row of a column.</summary>
    public static bool Matches(XptColumn column, int row, CohortCondition condition)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(condition);

        if (column.IsCharacter)
        {
            return MatchesText(column.GetString(row)?.Trim(), condition);
        }

        return MatchesNumber(column, row, condition);
    }

    private static CohortSelection Unchanged(IReadOnlyList<XptTable?> tables, XptTable primary, int subjects, bool filtered)
        => new()
        {
            Tables = tables,
            TotalRows = primary.RowCount,
            MatchedRows = primary.RowCount,
            TotalSubjects = subjects,
            MatchedSubjects = subjects,
            IsFiltered = filtered,
        };

    private static int CountSubjects(XptTable table)
    {
        var uid = table.FindColumn("USUBJID");
        if (uid is not { IsCharacter: true })
        {
            return table.RowCount;
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var row = 0; row < table.RowCount; row++)
        {
            var id = uid.GetString(row)?.Trim();
            if (!string.IsNullOrEmpty(id))
            {
                ids.Add(id);
            }
        }

        return ids.Count;
    }

    private static bool MatchesText(string? text, CohortCondition condition)
    {
        switch (condition.Operator)
        {
            case FilterOperator.IsMissing:
                return string.IsNullOrEmpty(text);
            case FilterOperator.IsNotMissing:
                return !string.IsNullOrEmpty(text);
        }

        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var value = condition.Value?.Trim();
        switch (condition.Operator)
        {
            case FilterOperator.Equals:
                return string.Equals(text, value ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            case FilterOperator.NotEquals:
                return !string.Equals(text, value ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            case FilterOperator.Contains:
                return value is not null && text.Contains(value, StringComparison.OrdinalIgnoreCase);
            case FilterOperator.NotContains:
                return value is null || !text.Contains(value, StringComparison.OrdinalIgnoreCase);
            case FilterOperator.In:
                return condition.Values is { } inValues && inValues.Any(v => string.Equals(text, v?.Trim(), StringComparison.OrdinalIgnoreCase));
            case FilterOperator.NotIn:
                return condition.Values is not { } notInValues
                       || !notInValues.Any(v => string.Equals(text, v?.Trim(), StringComparison.OrdinalIgnoreCase));
            default:
                if (!TryParseNumber(text, out var number) || !TryParseNumber(condition.Value, out var bound))
                {
                    return false;
                }

                return Compare(number, bound, condition.Operator);
        }
    }

    private static bool MatchesNumber(XptColumn column, int row, CohortCondition condition)
    {
        var number = column.GetNumber(row);
        switch (condition.Operator)
        {
            case FilterOperator.IsMissing:
                return number is null;
            case FilterOperator.IsNotMissing:
                return number is not null;
        }

        if (number is null)
        {
            return false;
        }

        var display = column.GetDisplay(row)?.Trim() ?? string.Empty;
        switch (condition.Operator)
        {
            case FilterOperator.Contains:
                return condition.Value is { } contains && display.Contains(contains.Trim(), StringComparison.OrdinalIgnoreCase);
            case FilterOperator.NotContains:
                return condition.Value is not { } notContains || !display.Contains(notContains.Trim(), StringComparison.OrdinalIgnoreCase);
            case FilterOperator.In:
                return condition.Values is { } inValues && inValues.Any(v => MatchesListedValue(display, number.Value, v));
            case FilterOperator.NotIn:
                return condition.Values is not { } notInValues || !notInValues.Any(v => MatchesListedValue(display, number.Value, v));
            case FilterOperator.Between:
                if (!TryParseNumber(condition.Value, out var low) || !TryParseNumber(condition.Value2, out var high))
                {
                    return false;
                }

                if (low > high)
                {
                    (low, high) = (high, low);
                }

                return number.Value >= low - Tolerance(low, number.Value) && number.Value <= high + Tolerance(high, number.Value);
            default:
                if (!TryParseNumber(condition.Value, out var bound))
                {
                    return false;
                }

                return Compare(number.Value, bound, condition.Operator);
        }
    }

    private static bool MatchesListedValue(string display, double number, string? candidate)
    {
        if (string.Equals(display, candidate?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return TryParseNumber(candidate, out var parsed) && Math.Abs(parsed - number) <= Tolerance(parsed, number);
    }

    private static bool Compare(double value, double bound, FilterOperator op)
    {
        var tolerance = Tolerance(value, bound);
        return op switch
        {
            FilterOperator.Equals => Math.Abs(value - bound) <= tolerance,
            FilterOperator.NotEquals => Math.Abs(value - bound) > tolerance,
            FilterOperator.GreaterThan => value > bound + tolerance,
            FilterOperator.GreaterOrEqual => value >= bound - tolerance,
            FilterOperator.LessThan => value < bound - tolerance,
            FilterOperator.LessOrEqual => value <= bound + tolerance,
            _ => false,
        };
    }

    private static double Tolerance(double a, double b) => 1e-9d * Math.Max(1d, Math.Max(Math.Abs(a), Math.Abs(b)));

    private static bool TryParseNumber(string? text, out double value)
    {
        value = 0d;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        const NumberStyles styles = NumberStyles.Float | NumberStyles.AllowThousands;
        return double.TryParse(trimmed, styles, CultureInfo.InvariantCulture, out value)
               || double.TryParse(trimmed, styles, CultureInfo.CurrentCulture, out value);
    }
}
