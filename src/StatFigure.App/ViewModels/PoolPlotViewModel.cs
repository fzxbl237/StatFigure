using System.Globalization;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Adam;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Xpt;

namespace StatFigure.App.ViewModels;

/// <summary>Sort choice shown in the pool plot toolbar.</summary>
public sealed record SortOption(string Label, string Hint, PoolPlotSortOrder Order);

/// <summary>Drives the pool plot view: parameter selection, sorting, KPI numbers and chart data.</summary>
public sealed partial class PoolPlotViewModel : ObservableObject
{
    private XptTable? _table;
    private XptTable? _responseTable;
    private string? _filterDescription;

    public PoolPlotViewModel(XptTable table, AdamDatasetKind kind, XptTable? responseTable = null)
    {
        _table = table;
        _responseTable = responseTable;
        DatasetName = table.Name;
        DatasetKindText = AdamDatasetDetector.DisplayName(kind);
        IsSupported = PoolPlotBuilder.CanBuild(table);
        SortOptions =
        [
            new SortOption("持续时间降序", "长 → 短", PoolPlotSortOrder.DurationDescending),
            new SortOption("持续时间升序", "短 → 长", PoolPlotSortOrder.DurationAscending),
            new SortOption("按治疗组分组", "组内长 → 短", PoolPlotSortOrder.GroupThenDuration),
        ];
        _selectedSort = SortOptions[0];

        if (!IsSupported)
        {
            var probe = PoolPlotBuilder.Build(table, new PoolPlotRequest("OS"));
            UnsupportedMessage = probe.Error ?? "当前数据集不包含泳池图所需变量。";
            Parameters = [];
            return;
        }

        Parameters = new ObservableCollection<PoolParameterOption>(PoolPlotBuilder.ListParameters(table));
        _selectedParameter = Parameters.FirstOrDefault(p => p.Code.Equals("OS", StringComparison.OrdinalIgnoreCase))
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

    /// <summary>False when the loaded dataset is not ADTTE; the view then shows <see cref="UnsupportedMessage"/>.</summary>
    public bool IsSupported { get; }

    public string UnsupportedMessage { get; } = string.Empty;

    public ObservableCollection<PoolParameterOption> Parameters { get; }

    public IReadOnlyList<SortOption> SortOptions { get; }

    [ObservableProperty]
    private PoolParameterOption? _selectedParameter;

    [ObservableProperty]
    private SortOption _selectedSort;

    [ObservableProperty]
    private bool _showValues = true;

    [ObservableProperty]
    private PoolPlotData? _plotData;

    [ObservableProperty]
    private string? _errorMessage;

    public string Eyebrow => DatasetKindText;

    public string Title => PlotData is { } data
        ? $"{ParameterDisplay.Name(data.ParameterCode, data.ParameterName)}（{data.ParameterCode}）泳池图"
        : "泳池图";

    public string Subtitle => PlotData is { } data
        ? $"{data.ParameterName} · PARAMCD = {data.ParameterCode} · 按 {data.GroupVariable} 分组"
        : IsSupported
            ? "选择分析参数后自动生成"
            : "需要包含 USUBJID、PARAMCD、AVAL、CNSR 的 ADTTE 数据集";

    public string TotalText => PlotData?.Subjects.Count.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string EventText => PlotData?.EventCount.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string CensoredText => PlotData?.CensoredCount.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string MedianText => PlotData is { } data
        ? data.MedianDuration.ToString("0.00", CultureInfo.InvariantCulture)
        : "—";

    public string MedianUnit => PlotData is { } data && !string.IsNullOrEmpty(data.TimeUnit) ? data.TimeUnit : string.Empty;

    public string RangeText => PlotData is { } data
        ? string.Create(CultureInfo.InvariantCulture, $"范围 {data.MinDuration:0.00} – {data.MaxDuration:0.00}{(string.IsNullOrEmpty(data.TimeUnit) ? string.Empty : " " + data.TimeUnit)}")
        : string.Empty;

    public string FooterLeft => PlotData is { HasMarkers: true }
        ? "悬停条形查看受试者明细，悬停标记查看单次缓解评估；浅色带箭头的条形表示删失。"
        : "悬停条形查看受试者明细；浅色带箭头的条形表示删失。";

    public string FooterRight => PlotData is { } data
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"数据源 {data.DatasetName} · 按 {data.GroupVariable} 分组 · {data.Subjects.Count} 例受试者")
          + (data.HasMarkers ? $" · 标记来源 {data.MarkerDatasetName}（{data.MarkerParameterCode}，{data.MarkerCount} 个）" : string.Empty)
          + FilterSuffix
        : string.Empty;

    public string EmptyLabel => ErrorMessage ?? "暂无可展示的数据";

    /// <summary>Logical canvas width used for SVG/HTML export.</summary>
    public double ExportWidth => 1200d;

    /// <summary>Chart body height used for export, scaled to the number of subject lanes.</summary>
    public double ExportChartHeight => PlotData is { } data
        ? Math.Clamp(250d + data.Subjects.Count * 24d, 420d, 1400d)
        : 480d;

    /// <summary>Suggested file name (without extension) for exported files.</summary>
    public string ExportBaseFileName => PlotData is { } data
        ? $"{data.DatasetName}_{data.ParameterCode}_泳池图"
        : "泳池图";

    /// <summary>Snapshot of the on-screen header, KPI cards and footer used to wrap exported charts.</summary>
    public ChartExportInfo BuildExportInfo() => new()
    {
        Eyebrow = Eyebrow,
        Title = Title,
        Subtitle = Subtitle,
        Metrics =
        [
            new ChartExportMetric("受试者数", TotalText, "例", "当前参数下的全部受试者"),
            new ChartExportMetric("事件数", EventText, "例", "发生终点事件（CNSR = 0）"),
            new ChartExportMetric("删失数", CensoredText, "例", "删失（CNSR = 1）"),
            new ChartExportMetric("中位持续时间", MedianText, MedianUnit, RangeText),
        ],
        Footer = FooterLeft,
        Source = FooterRight,
    };

    partial void OnSelectedParameterChanged(PoolParameterOption? value) => Rebuild();

    partial void OnSelectedSortChanged(SortOption value) => Rebuild();

    partial void OnPlotDataChanged(PoolPlotData? value) => NotifyDerived();

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(EmptyLabel));
        OnPropertyChanged(nameof(HasError));
    }

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>
    /// Replaces the source tables after a cohort filter or grouping-variable change and rebuilds the chart while keeping
    /// the current parameter, sort order and toggles.
    /// </summary>
    public void UpdateCohort(XptTable table, XptTable? responseTable, string? groupVariable, string? filterDescription)
    {
        if (ReferenceEquals(_table, table)
            && ReferenceEquals(_responseTable, responseTable)
            && string.Equals(GroupVariable, groupVariable, StringComparison.OrdinalIgnoreCase)
            && string.Equals(_filterDescription, filterDescription, StringComparison.Ordinal))
        {
            return;
        }

        _table = table;
        _responseTable = responseTable;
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

        var code = SelectedParameter?.Code ?? "OS";
        var order = SelectedSort?.Order ?? PoolPlotSortOrder.DurationDescending;
        var result = PoolPlotBuilder.Build(_table, new PoolPlotRequest(code, order, GroupVariable), _responseTable);
        ErrorMessage = result.IsSuccess ? null : result.Error;
        PlotData = result.Data;
    }

    private void NotifyDerived()
    {
        OnPropertyChanged(nameof(Eyebrow));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(EventText));
        OnPropertyChanged(nameof(CensoredText));
        OnPropertyChanged(nameof(MedianText));
        OnPropertyChanged(nameof(MedianUnit));
        OnPropertyChanged(nameof(RangeText));
        OnPropertyChanged(nameof(FooterLeft));
        OnPropertyChanged(nameof(FooterRight));
        OnPropertyChanged(nameof(EmptyLabel));
    }
}
