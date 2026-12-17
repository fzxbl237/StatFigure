using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using StatFigure.Charts;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Adam;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Waterfall;
using StatFigure.Core.Xpt;

namespace StatFigure.App.ViewModels;

/// <summary>One response-category chip above the waterfall chart: colour, name, count and percentage.</summary>
public sealed class WaterfallResponseSummary
{
    public required string Name { get; init; }

    public required string CountText { get; init; }

    public required IBrush DotBrush { get; init; }
}

/// <summary>Drives the waterfall view: parameter selection, toggles, KPI numbers and chart data.</summary>
public sealed partial class WaterfallChartViewModel : ObservableObject
{
    private XptTable? _table;
    private XptTable? _responseTable;
    private string? _filterDescription;

    public WaterfallChartViewModel(XptTable table, AdamDatasetKind kind, XptTable? responseTable = null)
    {
        _table = table;
        _responseTable = responseTable;
        DatasetName = table.Name;
        DatasetKindText = AdamDatasetDetector.DisplayName(kind);
        IsSupported = WaterfallBuilder.CanBuild(table);

        if (!IsSupported)
        {
            var probe = WaterfallBuilder.Build(table, new WaterfallRequest("SUMDIAM"));
            UnsupportedMessage = probe.Error ?? "当前数据集不包含瀑布图所需变量。";
            Parameters = [];
            return;
        }

        Parameters = new ObservableCollection<PoolParameterOption>(WaterfallBuilder.ListParameters(table));
        if (Parameters.Count == 0)
        {
            IsSupported = false;
            var probe = WaterfallBuilder.Build(table, new WaterfallRequest("SUMDIAM"));
            UnsupportedMessage = probe.Error ?? "当前数据集没有可用于瀑布图的基线后肿瘤评估记录。";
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

    /// <summary>False when the loaded dataset cannot drive a waterfall plot; the view then shows <see cref="UnsupportedMessage"/>.</summary>
    public bool IsSupported { get; private set; }

    public string UnsupportedMessage { get; } = string.Empty;

    public ObservableCollection<PoolParameterOption> Parameters { get; }

    /// <summary>Response-category chips shown between the KPI cards and the chart.</summary>
    public ObservableCollection<WaterfallResponseSummary> ResponseSummaries { get; } = [];

    [ObservableProperty]
    private PoolParameterOption? _selectedParameter;

    [ObservableProperty]
    private bool _showThresholds = true;

    [ObservableProperty]
    private bool _showValues = true;

    [ObservableProperty]
    private WaterfallPlotData? _plotData;

    [ObservableProperty]
    private string? _errorMessage;

    public string Eyebrow => DatasetKindText;

    public string Title => PlotData is { } data
        ? $"{ParameterDisplay.Name(data.ParameterCode, data.ParameterName)}（{data.ParameterCode}）瀑布图"
        : "瀑布图";

    public string Subtitle => PlotData is { } data
        ? $"{data.ParameterName} · PARAMCD = {data.ParameterCode} · 按 {data.GroupVariable} 分组"
        : IsSupported
            ? "选择分析参数后自动生成"
            : "需要包含 USUBJID、PARAMCD、AVAL 及 BASE / CHG / PCHG 的 ADTR 数据集";

    public string TotalText => PlotData?.Subjects.Count.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string ResponderText => PlotData is { } data
        ? (data.CountCategory(ResponseCategory.CompleteResponse) + data.CountCategory(ResponseCategory.PartialResponse))
            .ToString(CultureInfo.InvariantCulture)
        : "—";

    public string ResponderSub => PlotData is { } data
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"CR {data.CountCategory(ResponseCategory.CompleteResponse)} 例 · PR {data.CountCategory(ResponseCategory.PartialResponse)} 例")
        : string.Empty;

    public string DiseaseControlText => PlotData is { } data
        ? (data.CountCategory(ResponseCategory.CompleteResponse)
           + data.CountCategory(ResponseCategory.PartialResponse)
           + data.CountCategory(ResponseCategory.StableDisease)).ToString(CultureInfo.InvariantCulture)
        : "—";

    public string DiseaseControlSub
    {
        get
        {
            if (PlotData is not { } data || data.Subjects.Count == 0)
            {
                return string.Empty;
            }

            var count = data.CountCategory(ResponseCategory.CompleteResponse)
                        + data.CountCategory(ResponseCategory.PartialResponse)
                        + data.CountCategory(ResponseCategory.StableDisease);
            return string.Create(
                CultureInfo.InvariantCulture,
                $"疾病控制率 {count} / {data.Subjects.Count} = {count * 100d / data.Subjects.Count:0.0}%");
        }
    }

    public string MedianText => PlotData is { } data
        ? WaterfallPlotData.FormatPercent(data.MedianPercentChange)
        : "—";

    public string RangeText => PlotData is { } data && data.Subjects.Count > 0
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"范围 {WaterfallPlotData.FormatPercent(data.MinPercentChange)} – {WaterfallPlotData.FormatPercent(data.MaxPercentChange)}")
        : string.Empty;

    public string FooterLeft => ShowThresholds
        ? "悬停条形查看最佳变化与缓解评估明细；虚线为 RECIST 阈值（-30% / +20%）。"
        : "悬停条形查看最佳变化与缓解评估明细。";

    public string FooterRight => PlotData is { } data
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"数据源 {data.DatasetName} · 按 {data.GroupVariable} 分组 · {data.Subjects.Count} 例受试者")
          + (data.HasResponseMapping
              ? $" · 缓解来源 {data.ResponseDatasetName}（{data.ResponseParameterCode}，{data.ResponseMatchedCount}/{data.Subjects.Count} 例）"
              : " · 缓解类别按 RECIST 阈值推断")
          + FilterSuffix
        : string.Empty;

    public string EmptyLabel => ErrorMessage ?? "暂无可展示的数据";

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>Logical canvas width used for SVG/HTML export.</summary>
    public double ExportWidth => 1200d;

    /// <summary>Chart body height used for export.</summary>
    public double ExportChartHeight => 520d;

    /// <summary>Suggested file name (without extension) for exported files.</summary>
    public string ExportBaseFileName => PlotData is { } data
        ? $"{data.DatasetName}_{data.ParameterCode}_瀑布图"
        : "瀑布图";

    /// <summary>Snapshot of the on-screen header, KPI cards, response chips and footer used to wrap exported charts.</summary>
    public ChartExportInfo BuildExportInfo() => new()
    {
        Eyebrow = Eyebrow,
        Title = Title,
        Subtitle = Subtitle,
        Metrics =
        [
            new ChartExportMetric("受试者数", TotalText, "例", "当前参数下的可评估受试者"),
            new ChartExportMetric("缓解（CR + PR）", ResponderText, "例", ResponderSub),
            new ChartExportMetric("疾病控制（CR + PR + SD）", DiseaseControlText, "例", DiseaseControlSub),
            new ChartExportMetric("中位最佳变化", MedianText, null, RangeText),
        ],
        GroupNotes = ResponseSummaries
            .Select(s => new ChartExportGroupNote(s.Name, s.CountText, HexColor(s.DotBrush)))
            .ToList(),
        Footer = FooterLeft,
        Source = FooterRight,
    };

    private static string HexColor(IBrush brush)
        => brush is ISolidColorBrush solid
            ? $"#{solid.Color.R:X2}{solid.Color.G:X2}{solid.Color.B:X2}"
            : "#64748B";

    partial void OnSelectedParameterChanged(PoolParameterOption? value) => Rebuild();

    partial void OnShowThresholdsChanged(bool value) => OnPropertyChanged(nameof(FooterLeft));

    partial void OnPlotDataChanged(WaterfallPlotData? value) => NotifyDerived();

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(EmptyLabel));
        OnPropertyChanged(nameof(HasError));
    }

    /// <summary>
    /// Replaces the source tables after a cohort filter or grouping-variable change and rebuilds the chart while keeping
    /// the current parameter and toggles.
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

        var code = SelectedParameter?.Code ?? "SUMDIAM";
        var result = WaterfallBuilder.Build(_table, new WaterfallRequest(code, GroupVariable), _responseTable);
        ErrorMessage = result.IsSuccess ? null : result.Error;
        PlotData = result.Data;
        RefreshResponseSummaries(result.Data);
    }

    private void RefreshResponseSummaries(WaterfallPlotData? data)
    {
        ResponseSummaries.Clear();
        if (data is null || data.Subjects.Count == 0)
        {
            return;
        }

        foreach (var category in Enum.GetValues<ResponseCategory>())
        {
            var count = data.CountCategory(category);
            if (count == 0)
            {
                continue;
            }

            var code = PoolChartDefaults.ResponseCode(category);
            var label = ResponseCategories.Label(category);
            ResponseSummaries.Add(new WaterfallResponseSummary
            {
                Name = $"{code} {label}",
                CountText = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{count} 例 · {count * 100d / data.Subjects.Count:0.0}%"),
                DotBrush = new ImmutableSolidColorBrush(PoolChartDefaults.ResponseColor(category)),
            });
        }
    }

    private void NotifyDerived()
    {
        OnPropertyChanged(nameof(Eyebrow));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(ResponderText));
        OnPropertyChanged(nameof(ResponderSub));
        OnPropertyChanged(nameof(DiseaseControlText));
        OnPropertyChanged(nameof(DiseaseControlSub));
        OnPropertyChanged(nameof(MedianText));
        OnPropertyChanged(nameof(RangeText));
        OnPropertyChanged(nameof(FooterLeft));
        OnPropertyChanged(nameof(FooterRight));
        OnPropertyChanged(nameof(EmptyLabel));
    }
}
