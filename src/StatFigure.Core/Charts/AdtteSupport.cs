using StatFigure.Core.Xpt;

namespace StatFigure.Core.Charts;

/// <summary>Column conventions shared by the time-to-event chart builders (pool plot, Kaplan-Meier).</summary>
internal static class AdtteSupport
{
    /// <summary>Candidate character columns for the treatment group, in priority order.</summary>
    internal static readonly string[] GroupCandidates = ["TRTP", "TRTA", "ARM", "ACTARM", "TRT01P", "TRT01A"];

    /// <summary>Candidate numeric columns that give the treatment group an explicit display order.</summary>
    internal static readonly string[] GroupNumberCandidates = ["TRTPN", "TRTAN", "ARMN", "TRT01PN", "TRT01AN"];

    /// <summary>
    /// Finds the column that holds the analysis groups. When <paramref name="preferred"/> names an existing column it
    /// is used as-is (character or numeric, formatted through its display format); otherwise the first character column
    /// among <see cref="GroupCandidates"/> is returned.
    /// </summary>
    internal static XptColumn? FindGroupColumn(XptTable table, out string variable, string? preferred = null)
    {
        if (!string.IsNullOrWhiteSpace(preferred))
        {
            var chosen = table.FindColumn(preferred.Trim());
            if (chosen is not null && (chosen.IsCharacter || chosen.IsNumeric))
            {
                variable = chosen.Variable.Name;
                return chosen;
            }
        }

        foreach (var candidate in GroupCandidates)
        {
            var column = table.FindColumn(candidate);
            if (column is not null && column.IsCharacter)
            {
                variable = column.Variable.Name;
                return column;
            }
        }

        variable = "全部受试者";
        return null;
    }

    /// <summary>
    /// Reads the group label of one row. Character columns return their text; numeric columns return their formatted
    /// display value so that variables such as AGE or SEXN can be used as a grouping variable.
    /// </summary>
    internal static string? ReadGroup(XptColumn? groupColumn, int row)
    {
        if (groupColumn is null)
        {
            return null;
        }

        var raw = groupColumn.IsCharacter ? groupColumn.GetString(row) : groupColumn.GetDisplay(row);
        return raw?.Trim();
    }

    /// <summary>
    /// Finds the numeric column that orders the treatment groups, when there is a group column. A user-selected
    /// grouping variable only uses its paired treatment number column (for example TRTP → TRTPN); other variables fall
    /// back to first-appearance order.
    /// </summary>
    internal static XptColumn? FindGroupNumberColumn(XptTable table, XptColumn? groupColumn, string? preferred = null)
    {
        if (groupColumn is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(preferred))
        {
            var chosen = preferred.Trim();
            for (var i = 0; i < GroupCandidates.Length && i < GroupNumberCandidates.Length; i++)
            {
                if (!string.Equals(GroupCandidates[i], chosen, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var paired = table.FindColumn(GroupNumberCandidates[i]);
                return paired is not null && paired.IsNumeric ? paired : null;
            }

            return null;
        }

        foreach (var candidate in GroupNumberCandidates)
        {
            var column = table.FindColumn(candidate);
            if (column is not null && column.IsNumeric)
            {
                return column;
            }
        }

        return null;
    }

    /// <summary>Sorts the legend order: by numeric treatment number when every group has one, otherwise first appearance.</summary>
    internal static void OrderGroups(
        List<string> groupOrder,
        Dictionary<string, int> groupCounts,
        Dictionary<string, double> groupNumbers,
        XptColumn? groupColumn)
    {
        if (groupColumn is not null && groupNumbers.Count == groupOrder.Count && groupNumbers.Count > 0)
        {
            groupOrder.Sort((a, b) =>
            {
                var compare = groupNumbers[a].CompareTo(groupNumbers[b]);
                return compare != 0 ? compare : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });
        }
    }

    /// <summary>Infers the display unit of AVAL from the PARAM text (months, weeks, days ...).</summary>
    internal static string ResolveTimeUnit(string parameterName)
    {
        var text = parameterName.ToLowerInvariant();
        if (text.Contains("month", StringComparison.Ordinal))
        {
            return "个月";
        }

        if (text.Contains("year", StringComparison.Ordinal))
        {
            return "年";
        }

        if (text.Contains("week", StringComparison.Ordinal))
        {
            return "周";
        }

        if (text.Contains("day", StringComparison.Ordinal))
        {
            return "天";
        }

        if (parameterName.Contains("月", StringComparison.Ordinal))
        {
            return "个月";
        }

        if (parameterName.Contains("年", StringComparison.Ordinal))
        {
            return "年";
        }

        if (parameterName.Contains("周", StringComparison.Ordinal))
        {
            return "周";
        }

        if (parameterName.Contains("天", StringComparison.Ordinal) || parameterName.Contains("日", StringComparison.Ordinal))
        {
            return "天";
        }

        return string.Empty;
    }
}
