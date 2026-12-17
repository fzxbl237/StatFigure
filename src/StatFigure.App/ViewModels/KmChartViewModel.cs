using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using StatFigure.Charts;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Adam;
using StatFigure.Core.Charts.Km;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Xpt;

namespace StatFigure.App.ViewModels;

/// <summary>One treatment group chip above the Kaplan-Meier chart: colour, name, counts and median with 95% CI.</summary>
public sealed class KmGroupSummary
{
    public required string Name { get; init; }

    public required string CountText { get; init; }

    public required string MedianText { get; init; }

    public required IBrush DotBrush { get; init; }
}

/// <summary>Drives the Kaplan-Meier view: parameter selection, toggles, KPI numbers and chart data.</summary>
public sealed partial class KmChartViewModel : ObservableObject
{
    private XptTable? _table;
    private string? _filterDescription;

    public KmChartViewModel(XptTable table, AdamDatasetKind kind)
    {
        _table = table;
        DatasetName = table.Name;
        DatasetKindText = AdamDatasetDetector.DisplayName(kind);
        IsSupported = KmBuilder.CanBuild(table);

        if (!IsSupported)
        {
            var probe = KmBuilder.Build(table, new KmRequest("OS"));
            UnsupportedMessage = probe.Error ?? "当前数据集不包含生存分析所需变量。";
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

    /// <summary>Per-group summary chips shown between the KPI cards and the chart.</summary>
    public ObservableCollection<KmGroupSummary> GroupSummaries { get; } = [];

    [ObservableProperty]
    private PoolParameterOption? _selectedParameter;

    [ObservableProperty]
    private bool _showConfidenceInterval = true;

    [ObservableProperty]
    private bool _showRiskTable = true;

    [ObservableProperty]
    private KmPlotData? _plotData;

    [ObservableProperty]
    private string? _errorMessage;

    public string Eyebrow => DatasetKindText;

    public string Title => PlotData is { } data
        ? $"{ParameterDisplay.Name(data.ParameterCode, data.ParameterName)}（{data.ParameterCode}）Kaplan-Meier 曲线"
        : "Kaplan-Meier 曲线";

    public string Subtitle => PlotData is { } data
        ? $"{data.ParameterName} · PARAMCD = {data.ParameterCode} · 按 {data.GroupVariable} 分组"
        : IsSupported
            ? "选择分析参数后自动生成"
            : "需要包含 USUBJID、PARAMCD、AVAL、CNSR 的 ADTTE 数据集";

    public string TotalText => PlotData is { } data
        ? data.Groups.Sum(g => g.SubjectCount).ToString(CultureInfo.InvariantCulture)
        : "—";

    public string EventText => PlotData is { } data
        ? data.EventCount.ToString(CultureInfo.InvariantCulture)
        : "—";

    public string CensoredText => PlotData is { } data
        ? data.CensoredCount.ToString(CultureInfo.InvariantCulture)
        : "—";

    /// <summary>Formatted log-rank p value, or a dash when the test is not applicable.</summary>
    public string LogRankText => PlotData?.LogRankPValue is { } p
        ? p < 0.001d
            ? "<0.001"
            : p.ToString("0.000", CultureInfo.InvariantCulture)
        : "—";

    public string LogRankSub => PlotData is { } data
        ? data.LogRankChiSquare is { } chi && data.LogRankDegreesOfFreedom > 0
            ? string.Create(CultureInfo.InvariantCulture, $"χ² = {chi:0.00} · 自由度 {data.LogRankDegreesOfFreedom}")
            : "仅单个治疗组，未做组间检验"
        : string.Empty;

    public string FooterLeft => "悬停曲线查看生存率与风险人数；悬停中位生存期标记查看中位值及 95% CI；+ 表示删失。";

    public string FooterRight => PlotData is { } data
        ? (data.LogRankPValue is not null
            ? $"数据源 {data.DatasetName} · 按 {data.GroupVariable} 分组 · {data.Groups.Count} 个治疗组 · Log-rank P = {LogRankText}"
            : $"数据源 {data.DatasetName} · 按 {data.GroupVariable} 分组 · {data.Groups.Count} 个治疗组") + FilterSuffix
        : string.Empty;

    public string EmptyLabel => ErrorMessage ?? "暂无可展示的数据";

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>Logical canvas width used for SVG/HTML export.</summary>
    public double ExportWidth => 1200d;

    /// <summary>Chart body height used for export; taller when the number-at-risk table is shown.</summary>
    public double ExportChartHeight => ShowRiskTable ? 560d : 460d;

    /// <summary>Suggested file name (without extension) for exported files.</summary>
    public string ExportBaseFileName => PlotData is { } data
        ? $"{data.DatasetName}_{data.ParameterCode}_KM曲线"
        : "KM曲线";

    /// <summary>Snapshot of the on-screen header, KPI cards, group chips and footer used to wrap exported charts.</summary>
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
            new ChartExportMetric("Log-rank P 值", LogRankText, null, LogRankSub),
        ],
        GroupNotes = GroupSummaries
            .Select(s => new ChartExportGroupNote(s.Name, $"{s.CountText} · {s.MedianText}", HexColor(s.DotBrush)))
            .ToList(),
        Footer = FooterLeft,
        Source = FooterRight,
    };

    private static string HexColor(IBrush brush)
        => brush is ISolidColorBrush solid
            ? $"#{solid.Color.R:X2}{solid.Color.G:X2}{solid.Color.B:X2}"
            : "#64748B";

    partial void OnSelectedParameterChanged(PoolParameterOption? value) => Rebuild();

    partial void OnPlotDataChanged(KmPlotData? value) => NotifyDerived();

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

        var code = SelectedParameter?.Code ?? "OS";
        var result = KmBuilder.Build(_table, new KmRequest(code, GroupVariable));
        ErrorMessage = result.IsSuccess ? null : result.Error;
        PlotData = result.Data;
        RefreshGroupSummaries(result.Data);
    }

    private void RefreshGroupSummaries(KmPlotData? data)
    {
        GroupSummaries.Clear();
        if (data is null)
        {
            return;
        }

        foreach (var group in data.Groups)
        {
            var countText = string.Create(
                CultureInfo.InvariantCulture,
                $"n={group.SubjectCount} · 事件 {group.EventCount} · 删失 {group.CensoredCount}");
            var medianText = group.MedianSurvival is { } value
                ? $"中位生存期 {data.FormatTime(value)} · 95% CI {data.FormatMedianCi(group)}"
                : "中位生存期未达到";
            GroupSummaries.Add(new KmGroupSummary
            {
                Name = group.Name,
                CountText = countText,
                MedianText = medianText,
                DotBrush = new ImmutableSolidColorBrush(PoolChartDefaults.SeriesColor(null, group.ColorIndex)),
            });
        }
    }

    private void NotifyDerived()
    {
        OnPropertyChanged(nameof(Eyebrow));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(EventText));
        OnPropertyChanged(nameof(CensoredText));
        OnPropertyChanged(nameof(LogRankText));
        OnPropertyChanged(nameof(LogRankSub));
        OnPropertyChanged(nameof(FooterRight));
        OnPropertyChanged(nameof(EmptyLabel));
    }
}
