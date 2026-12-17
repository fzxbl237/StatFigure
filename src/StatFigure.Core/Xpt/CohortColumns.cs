using StatFigure.Core.Charts;

namespace StatFigure.Core.Xpt;

/// <summary>One column offered by the cohort filter / grouping selectors.</summary>
public sealed record CohortColumnOption(string Name, string Label, bool IsCharacter, bool IsNumeric, string? SourceName = null)
{
    /// <summary>Short label such as "TRTP · 计划治疗组", or "AGE · 年龄（ADSL）" when the column comes from another dataset.</summary>
    public string DisplayLabel
    {
        get
        {
            var text = string.IsNullOrWhiteSpace(Label) || string.Equals(Label, Name, StringComparison.OrdinalIgnoreCase)
                ? Name
                : $"{Name} · {Label}";
            return string.IsNullOrEmpty(SourceName) ? text : $"{text}（{SourceName}）";
        }
    }
}

/// <summary>One distinct value of a column and how many rows carry it.</summary>
public sealed record CohortValueCount(string Value, int Count);

/// <summary>Column helpers shared by the Excel-style cohort filter and the grouping-variable selector.</summary>
public static class CohortColumns
{
    /// <summary>Columns of <paramref name="table"/> in dataset order.</summary>
    public static IReadOnlyList<CohortColumnOption> ListColumns(XptTable table, string? sourceName = null)
    {
        ArgumentNullException.ThrowIfNull(table);

        var options = new List<CohortColumnOption>(table.Variables.Count);
        foreach (var variable in table.Variables)
        {
            options.Add(new CohortColumnOption(
                variable.Name,
                variable.Label,
                variable.IsCharacter,
                variable.IsNumeric,
                sourceName));
        }

        return options;
    }

    /// <summary>
    /// Columns that can group the charts: preferred treatment columns first (TRTP, TRTA, ARM ...), then the other
    /// categorical character columns, then numeric columns with a small number of distinct values (for example AGE or SEXN).
    /// </summary>
    public static IReadOnlyList<CohortColumnOption> ListGroupVariables(
        XptTable table,
        int maxNumericDistinct = 20,
        int maxCharacterDistinct = 30)
    {
        ArgumentNullException.ThrowIfNull(table);

        var options = new List<CohortColumnOption>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var candidate in AdtteSupport.GroupCandidates)
        {
            var column = table.FindColumn(candidate);
            if (column is not null && column.IsCharacter && seen.Add(column.Variable.Name))
            {
                options.Add(ToOption(column));
            }
        }

        foreach (var variable in table.Variables)
        {
            if (!variable.IsCharacter || seen.Contains(variable.Name) || IsIdentifier(variable.Name))
            {
                continue;
            }

            // Constant columns and free-text identifiers make poor grouping variables; keep categorical columns.
            var distinct = CountDistinct(table, variable.Name);
            if (distinct > 1 && distinct <= maxCharacterDistinct)
            {
                var column = table.FindColumn(variable.Name);
                if (column is not null)
                {
                    seen.Add(variable.Name);
                    options.Add(ToOption(column));
                }
            }
        }

        foreach (var variable in table.Variables)
        {
            if (!variable.IsNumeric || seen.Contains(variable.Name) || IsIdentifier(variable.Name))
            {
                continue;
            }

            var distinct = CountDistinct(table, variable.Name);
            if (distinct > 1 && distinct <= maxNumericDistinct)
            {
                var column = table.FindColumn(variable.Name);
                if (column is not null)
                {
                    seen.Add(variable.Name);
                    options.Add(ToOption(column));
                }
            }
        }

        return options;
    }

    /// <summary>
    /// Distinct non-missing values of a column with row counts, ordered numerically for numeric columns and
    /// alphabetically for character columns.
    /// </summary>
    public static IReadOnlyList<CohortValueCount> ListDistinctValues(XptTable table, string variable, int maxValues = 200)
    {
        ArgumentNullException.ThrowIfNull(table);

        var column = table.FindColumn(variable);
        if (column is null)
        {
            return [];
        }

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var displayByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var row = 0; row < table.RowCount; row++)
        {
            var raw = column.IsCharacter ? column.GetString(row) : column.GetDisplay(row);
            var text = raw?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            if (counts.TryGetValue(text, out var count))
            {
                counts[text] = count + 1;
            }
            else
            {
                counts[text] = 1;
                displayByKey[text] = text;
            }
        }

        var values = counts.Keys.ToList();
        if (column.IsNumeric)
        {
            values.Sort((a, b) =>
            {
                var aNum = double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x);
                var bNum = double.TryParse(b, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y);
                if (aNum && bNum)
                {
                    var compare = x.CompareTo(y);
                    if (compare != 0)
                    {
                        return compare;
                    }
                }

                return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });
        }
        else
        {
            values.Sort(StringComparer.OrdinalIgnoreCase);
        }

        var result = new List<CohortValueCount>(Math.Min(values.Count, maxValues));
        foreach (var value in values.Take(maxValues))
        {
            result.Add(new CohortValueCount(displayByKey[value], counts[value]));
        }

        return result;
    }

    /// <summary>Smallest and largest finite numeric value of a numeric column.</summary>
    public static bool TryGetNumericRange(XptTable table, string variable, out double min, out double max)
    {
        ArgumentNullException.ThrowIfNull(table);

        min = 0d;
        max = 0d;
        var column = table.FindColumn(variable);
        if (column is null || !column.IsNumeric)
        {
            return false;
        }

        var found = false;
        for (var row = 0; row < table.RowCount; row++)
        {
            var value = column.GetNumber(row);
            if (value is null || !double.IsFinite(value.Value))
            {
                continue;
            }

            if (!found)
            {
                min = value.Value;
                max = value.Value;
                found = true;
            }
            else
            {
                if (value.Value < min)
                {
                    min = value.Value;
                }

                if (value.Value > max)
                {
                    max = value.Value;
                }
            }
        }

        return found;
    }

    private static bool IsIdentifier(string name)
        => string.Equals(name, "USUBJID", StringComparison.OrdinalIgnoreCase)
           || string.Equals(name, "SUBJID", StringComparison.OrdinalIgnoreCase)
           || string.Equals(name, "STUDYID", StringComparison.OrdinalIgnoreCase)
           || string.Equals(name, "SITEID", StringComparison.OrdinalIgnoreCase);

    private static CohortColumnOption ToOption(XptColumn column)
        => new(column.Variable.Name, column.Variable.Label, column.IsCharacter, column.IsNumeric);

    private static int CountDistinct(XptTable table, string variable)
    {
        var column = table.FindColumn(variable);
        if (column is null)
        {
            return 0;
        }

        var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var row = 0; row < table.RowCount; row++)
        {
            var raw = column.IsCharacter ? column.GetString(row) : column.GetDisplay(row);
            var text = raw?.Trim();
            if (!string.IsNullOrEmpty(text))
            {
                values.Add(text);
            }
        }

        return values.Count;
    }
}
