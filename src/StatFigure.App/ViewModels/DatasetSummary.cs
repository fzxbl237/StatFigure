using StatFigure.Core.Adam;
using StatFigure.Core.Xpt;

namespace StatFigure.App.ViewModels;

/// <summary>Summary of the loaded XPT file shown in the top bar and the sidebar data card.</summary>
public sealed class DatasetSummary
{
    public required string FileName { get; init; }

    public required string FilePath { get; init; }

    public required string SizeText { get; init; }

    public required string TableName { get; init; }

    public required string Label { get; init; }

    public required int RowCount { get; init; }

    public required int ColumnCount { get; init; }

    public required AdamDatasetKind Kind { get; init; }

    public required string KindDisplay { get; init; }

    public required string Badge { get; init; }

    public required double ParseMilliseconds { get; init; }

    public required XptTable Table { get; init; }

    public string ShapeText => $"{RowCount} 行 × {ColumnCount} 列";

    public string ParseText => ParseMilliseconds < 1d ? "<1 ms" : $"{ParseMilliseconds:0} ms";
}
