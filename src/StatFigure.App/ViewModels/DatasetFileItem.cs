using Avalonia.Media;
using Avalonia.Media.Immutable;
using StatFigure.Core.Adam;

namespace StatFigure.App.ViewModels;

/// <summary>One loaded XPT file shown in the sidebar so multi-file pairing stays visible.</summary>
public sealed class DatasetFileItem
{
    private static readonly IBrush s_primaryBrush = new ImmutableSolidColorBrush(Color.Parse("#2563EB"));
    private static readonly IBrush s_primaryBackground = new ImmutableSolidColorBrush(Color.Parse("#EAF1FF"));
    private static readonly IBrush s_markerBrush = new ImmutableSolidColorBrush(Color.Parse("#0E9F6E"));
    private static readonly IBrush s_markerBackground = new ImmutableSolidColorBrush(Color.Parse("#E6F7F0"));
    private static readonly IBrush s_waterfallBrush = new ImmutableSolidColorBrush(Color.Parse("#D97706"));
    private static readonly IBrush s_waterfallBackground = new ImmutableSolidColorBrush(Color.Parse("#FEF3E2"));
    private static readonly IBrush s_subgroupBrush = new ImmutableSolidColorBrush(Color.Parse("#DB2777"));
    private static readonly IBrush s_subgroupBackground = new ImmutableSolidColorBrush(Color.Parse("#FDEBF3"));
    private static readonly IBrush s_auxiliaryBrush = new ImmutableSolidColorBrush(Color.Parse("#64748B"));
    private static readonly IBrush s_auxiliaryBackground = new ImmutableSolidColorBrush(Color.Parse("#F1F5F9"));

    public required string FileName { get; init; }

    public required string Badge { get; init; }

    public required string DetailText { get; init; }

    public required IBrush BadgeForeground { get; init; }

    public required IBrush BadgeBackground { get; init; }

    public required IBrush IndicatorBrush { get; init; }

    public static DatasetFileItem From(LoadedDatasetFile file)
    {
        var (roleText, foreground, background) = file.Role switch
        {
            DatasetRole.Primary => ("主数据集", s_primaryBrush, s_primaryBackground),
            DatasetRole.MarkerSource => ("标记来源", s_markerBrush, s_markerBackground),
            DatasetRole.WaterfallSource => ("瀑布来源", s_waterfallBrush, s_waterfallBackground),
            DatasetRole.SubgroupSource => ("亚组来源", s_subgroupBrush, s_subgroupBackground),
            _ => ("已加载", s_auxiliaryBrush, s_auxiliaryBackground),
        };

        return new DatasetFileItem
        {
            FileName = file.FileName,
            Badge = AdamDatasetDetector.ShortName(file.Kind),
            DetailText = $"{roleText} · {file.Table.RowCount} 行 × {file.Table.Variables.Count} 列",
            BadgeForeground = foreground,
            BadgeBackground = background,
            IndicatorBrush = foreground,
        };
    }
}
