using System.Globalization;
using StatFigure.Core.Xpt;

namespace StatFigure.Core.Tests;

/// <summary>Builds small in-memory XPT tables so chart builders can be tested on hand-computable data.</summary>
internal static class TestTables
{
    internal static XptTable Create(string name, params (string Name, bool Numeric, object?[] Values)[] columns)
    {
        var variables = new XptVariable[columns.Length];
        var built = new XptColumn[columns.Length];
        for (var i = 0; i < columns.Length; i++)
        {
            var (columnName, numeric, values) = columns[i];
            variables[i] = new XptVariable
            {
                Name = columnName,
                Label = columnName,
                Type = numeric ? XptVariableType.Numeric : XptVariableType.Character,
                Length = numeric ? 8 : 32,
                Position = i * 8,
            };
            built[i] = numeric
                ? new XptColumn(
                    variables[i],
                    values.Select(v => v is null ? (double?)null : Convert.ToDouble(v, CultureInfo.InvariantCulture)).ToArray())
                : new XptColumn(variables[i], values.Select(v => v?.ToString()).ToArray());
        }

        return new XptTable(
            name,
            name,
            "TEST",
            "01JAN2024:00:00:00",
            "01JAN2024:00:00:00",
            variables,
            built,
            columns[0].Values.Length);
    }
}
