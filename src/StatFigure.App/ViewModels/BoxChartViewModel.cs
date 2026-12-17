using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using StatFigure.Charts;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Adam;
using StatFigure.Core.Charts.Box;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Xpt;

namespace StatFigure.App.ViewModels;

/// <summary>One treatment-group chip above the box chart: colour, name, observation count and subject count.</summary>
public sealed class BoxGroupChip
{
    public required string Name { get; init; }

    public required string CountText { get; init; }

    public required IBrush DotBrush { get; init; }
}

/// <summary>Drives the box view: parameter selection, display toggles, KPI numbers and chart data.</summary>
public sealed partial class BoxChartViewModel : ObservableObject
{
    private XptTable? _table;
    private string? _filterDescription;

    public BoxChartViewModel(XptTable table, AdamDatasetKind kind)
    {
        _table = table;
        DatasetName = table.Name;
        DatasetKindText = AdamDatasetDetector.DisplayName(kind);
        IsSupported = BoxBuilder.CanBuild(table);

        if (!IsSupported)
        {
            var probe = BoxBuilder.Build(table, new BoxPlotRequest("SUMDIAM"));
            UnsupportedMessage = probe.Error ?? "当前数据集不包含箱线图所需变量。";
            Parameters = [];
            return;
        }

        Parameters = new ObservableCollection<PoolParameterOption>(BoxBuilder.ListParameters(table));
        if (Parameters.Count == 0)
        {
            IsSupported = false;
            var probe = BoxBuilder.Build(table, new BoxPlotRequest("SUMDIAM"));
            UnsupportedMessage = probe.Error ?? "当前数据集没有可用于箱线图的数值记录。";
            return;
        }

        _selectedParameter = Parameters.FirstOrDefault(p => p.Code.Equals("SUMDIAM", StringComparison.OrdinalIgnoreCase))
            ?? Parameters.FirstOrDefault();
        Rebuild();
    }

    public string DatasetName { get; }

    /// <summary>User-selected grouping variable; <see langword="null"/> auto-detects the treatment variable.</summary>
    public string? GroupVariable { get; private set; }

    /// <summary>Active cohort filter summary ("SEX = F 且 AGE 介于 40 – 65"), or <see langword="null"/> when unfiltered.</summary>
    public string? FilterDescription
    {
        get => _filterDescription;
        set
        {
            if (string.Equals(_filterDescription, value, StringComparison.Ordinal))
            {
                return;
            }

            _filterDescription = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FooterRight));
        }
    }

    private string FilterSuffix => string.IsNullOrWhiteSpace(_filterDescription) ? string.Empty : $" · 已筛选：{_filterDescription}";

    public string DatasetKindText { get; }

    /// <summary>False when the loaded dataset cannot drive a box plot; the view then shows <see cref="UnsupportedMessage"/>.</summary>
    public bool IsSupported { get; private set; }

    public string UnsupportedMessage { get; } = string.Empty;

    public ObservableCollection<PoolParameterOption> Parameters { get; }

    /// <summary>Treatment-group chips shown between the KPI cards and the chart.</summary>
    public ObservableCollection<BoxGroupChip> GroupChips { get; } = [];

    [ObservableProperty]
    private PoolParameterOption? _selectedParameter;

    [ObservableProperty]
    private bool _showBaselineOnly;

    [ObservableProperty]
    private bool _showPoints = true;

    [ObservableProperty]
    private bool _showMean = true;

    [ObservableProperty]
    private BoxPlotData? _plotData;

    [ObservableProperty]
    private string? _errorMessage;

    public string Eyebrow => DatasetKindText;

    public string Title => PlotData is { } data
        ? $"{ParameterDisplay.Name(data.ParameterCode, data.ParameterName)}（{data.ParameterCode}）箱线图"
        : "箱线图";

    public string Subtitle => PlotData is { } data
        ? $"{data.ParameterName} · PARAMCD = {data.ParameterCode} · 按 {data.GroupVariable} 分组"
          + (data.BaselineOnly ? " · 仅基线记录" : string.Empty)
        : IsSupported
            ? "选择分析参数后自动生成"
            : "需要包含 USUBJID、PARAMCD 及数值型 AVAL 的 BDS / ADTR 数据集";

    public string SubjectText => PlotData is { } data
        ? data.TotalSubjects.ToString(CultureInfo.InvariantCulture)
        : "—";

    public string SubjectSub => PlotData is { } data
        ? data.Groups.Count > 1
            ? string.Create(CultureInfo.InvariantCulture, $"按 {data.GroupVariable} 分组 · {data.Groups.Count} 组")
            : $"单组 · {data.Groups[0].Group}"
        : string.Empty;

    public string ObservationText => PlotData is { } data
        ? data.TotalObservations.ToString(CultureInfo.InvariantCulture)
        : "—";

    public string ObservationSub => PlotData is { } data ? MedianObservationText(data) : string.Empty;

    public string OutlierText => PlotData is { } data
        ? data.TotalOutliers.ToString(CultureInfo.InvariantCulture)
        : "—";

    public string OutlierSub => PlotData is null ? string.Empty : "超出 1.5 × IQR 须线";

    public string PooledMedianText => PlotData is { } data
        ? BoxPlotData.FormatValue(data.PooledMedian)
        : "—";

    public string PooledMedianUnit => PlotData?.ValueUnit ?? string.Empty;

    public bool HasPooledUnit => PooledMedianUnit.Length > 0;

    public string PooledSub => PlotData is { } data
        ? $"Q1–Q3 {BoxPlotData.FormatValue(data.PooledQ1)}–{BoxPlotData.FormatValue(data.PooledQ3)}"
        : string.Empty;

    /// <summary>True when the built data came from a table with an ABLFL column; the baseline toggle is only shown then.</summary>
    public bool HasBaselineFlag => PlotData?.HasBaselineFlag ?? false;

    public string FooterLeft => "箱体为 Q1–Q3，中线为中位数，须线延伸至 1.5 × IQR 内最远观测；悬停分组查看分布明细。";

    public string FooterRight => PlotData is { } data
        ? $"数据源 {data.DatasetName} · 按 {data.GroupVariable} 分组 · {data.TotalSubjects} 例受试者"
          + (data.SkippedCount > 0 ? $" · 跳过缺失记录 {data.SkippedCount} 条" : string.Empty)
          + FilterSuffix
        : string.Empty;

    public string EmptyLabel => ErrorMessage ?? "暂无可展示的箱线图数据";

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>Logical canvas width used for SVG/HTML export.</summary>
    public double ExportWidth => 1200d;

    /// <summary>Chart body height used for export.</summary>
    public double ExportChartHeight => 460d;

    /// <summary>Suggested file name (without extension) for exported files.</summary>
    public string ExportBaseFileName => PlotData is { } data
        ? $"{data.DatasetName}_{data.ParameterCode}_箱线图" + (data.BaselineOnly ? "_基线" : string.Empty)
        : "箱线图";

    /// <summary>Snapshot of the on-screen header, KPI cards, group chips and footer used to wrap exported charts.</summary>
    public ChartExportInfo BuildExportInfo() => new()
    {
        Eyebrow = Eyebrow,
        Title = Title,
        Subtitle = Subtitle,
        Metrics =
        [
            new ChartExportMetric("受试者数", SubjectText, "例", SubjectSub),
            new ChartExportMetric("观察记录", ObservationText, "条", ObservationSub),
            new ChartExportMetric("离群值", OutlierText, "个", OutlierSub),
            new ChartExportMetric("合并中位数", PooledMedianText, HasPooledUnit ? PooledMedianUnit : null, PooledSub),
        ],
        GroupNotes = GroupChips
            .Select(c => new ChartExportGroupNote(c.Name, c.CountText, HexColor(c.DotBrush)))
            .ToList(),
        Footer = FooterLeft,
        Source = FooterRight,
    };

    private static string HexColor(IBrush brush)
        => brush is ISolidColorBrush solid
            ? $"#{solid.Color.R:X2}{solid.Color.G:X2}{solid.Color.B:X2}"
            : "#64748B";

    private static string MedianObservationText(BoxPlotData data)
    {
        if (data.Groups.Count == 1)
        {
            return $"共 {data.Groups[0].ObservationCount} 条记录";
        }

        var counts = data.Groups.Select(g => g.ObservationCount).OrderBy(c => c).ToArray();
        var middle = counts.Length / 2;
        if (counts.Length % 2 == 1)
        {
            return $"中位每组 {counts[middle]} 条";
        }

        var median = (counts[middle - 1] + counts[middle]) / 2d;
        return $"中位每组 {median.ToString("0.#", CultureInfo.InvariantCulture)} 条";
    }

    partial void OnSelectedParameterChanged(PoolParameterOption? value)
        => Rebuild();

    partial void OnShowBaselineOnlyChanged(bool value) => Rebuild();

    partial void OnPlotDataChanged(BoxPlotData? value) => NotifyDerived();

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(EmptyLabel));
        OnPropertyChanged(nameof(HasError));
    }

    /// <summary>
    /// Replaces the source table after a cohort filter or grouping-variable change and rebuilds the chart while keeping
    /// the current parameter and toggles.
    /// </summary>
    public void UpdateCohort(XptTable table, string? groupVariable, string? filterDescription)
    {
        if (ReferenceEquals(_table, table)
            && string.Equals(GroupVariable, groupVariable, StringComparison.OrdinalIgnoreCase)
            && string.Equals(_filterDescription, filterDescription, StringComparison.Ordinal))
        {
            return;
        }

        _table = table;
        GroupVariable = groupVariable;
        FilterDescription = filterDescription;
        Rebuild();
    }

    private void Rebuild()
    {
        if (_table is null || !IsSupported)
        {
            return;
        }

        var code = SelectedParameter?.Code ?? "SUMDIAM";
        var result = BoxBuilder.Build(_table, new BoxPlotRequest(code, ShowBaselineOnly, GroupVariable));
        ErrorMessage = result.IsSuccess ? null : result.Error;
        PlotData = result.Data;
        RefreshGroupChips(result.Data);
    }

    private void RefreshGroupChips(BoxPlotData? data)
    {
        GroupChips.Clear();
        if (data is null)
        {
            return;
        }

        foreach (var group in data.Groups)
        {
            GroupChips.Add(new BoxGroupChip
            {
                Name = group.Group,
                CountText = string.Create(CultureInfo.InvariantCulture, $"{group.ObservationCount} 条 · {group.SubjectCount} 例"),
                DotBrush = new ImmutableSolidColorBrush(PoolChartDefaults.SeriesColor(null, group.GroupIndex)),
            });
        }
    }

    private void NotifyDerived()
    {
        OnPropertyChanged(nameof(Eyebrow));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(SubjectText));
        OnPropertyChanged(nameof(SubjectSub));
        OnPropertyChanged(nameof(ObservationText));
        OnPropertyChanged(nameof(ObservationSub));
        OnPropertyChanged(nameof(OutlierText));
        OnPropertyChanged(nameof(OutlierSub));
        OnPropertyChanged(nameof(PooledMedianText));
        OnPropertyChanged(nameof(PooledMedianUnit));
        OnPropertyChanged(nameof(HasPooledUnit));
        OnPropertyChanged(nameof(PooledSub));
        OnPropertyChanged(nameof(HasBaselineFlag));
        OnPropertyChanged(nameof(FooterLeft));
        OnPropertyChanged(nameof(FooterRight));
        OnPropertyChanged(nameof(EmptyLabel));
        OnPropertyChanged(nameof(ExportBaseFileName));
    }
}
