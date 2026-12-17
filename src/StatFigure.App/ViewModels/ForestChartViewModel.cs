using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using StatFigure.Charts;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Adam;
using StatFigure.Core.Charts.Forest;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Xpt;

namespace StatFigure.App.ViewModels;

/// <summary>One summary chip above the forest chart: the two treatment arms and each subgroup dimension.</summary>
public sealed class ForestSummaryChip
{
    public required string Name { get; init; }

    public required string DetailText { get; init; }

    public required IBrush DotBrush { get; init; }
}

/// <summary>Drives the forest view: parameter and two-arm selection, interaction toggle, KPI numbers and chart data.</summary>
public sealed partial class ForestChartViewModel : ObservableObject
{
    private static readonly Color s_experimentalColor = Color.Parse("#DB2777");
    private static readonly Color s_referenceColor = Color.Parse("#64748B");
    private static readonly Color s_dimensionColor = Color.Parse("#F59E0B");

    private XptTable? _table;
    private XptTable? _subgroupTable;
    private bool _syncingGroups;
    private string? _filterDescription;

    public ForestChartViewModel(XptTable table, AdamDatasetKind kind, XptTable? subgroupTable = null)
    {
        _table = table;
        _subgroupTable = subgroupTable;
        DatasetName = table.Name;
        DatasetKindText = AdamDatasetDetector.DisplayName(kind);
        IsSupported = ForestBuilder.CanBuild(table);

        if (!IsSupported)
        {
            var probe = ForestBuilder.Build(table, new ForestRequest("OS"));
            UnsupportedMessage = probe.Error ?? "当前数据集不包含森林图所需变量。";
            Parameters = [];
            return;
        }

        Parameters = new ObservableCollection<PoolParameterOption>(ForestBuilder.ListParameters(table));
        if (Parameters.Count == 0)
        {
            IsSupported = false;
            var probe = ForestBuilder.Build(table, new ForestRequest("OS"));
            UnsupportedMessage = probe.Error ?? "当前数据集没有可比较两个治疗组的时间至事件参数。";
            return;
        }

        _selectedParameter = Parameters.FirstOrDefault(p => p.Code.Equals("OS", StringComparison.OrdinalIgnoreCase))
            ?? Parameters.FirstOrDefault();
        LoadParameter(_selectedParameter?.Code ?? "OS");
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

    /// <summary>False when the loaded dataset cannot drive a forest plot; the view then shows <see cref="UnsupportedMessage"/>.</summary>
    public bool IsSupported { get; private set; }

    public string UnsupportedMessage { get; } = string.Empty;

    public ObservableCollection<PoolParameterOption> Parameters { get; }

    /// <summary>Treatment groups available for the selected parameter, shared by both arm selectors.</summary>
    public ObservableCollection<string> GroupOptions { get; } = [];

    /// <summary>Summary chips shown between the KPI cards and the chart.</summary>
    public ObservableCollection<ForestSummaryChip> Summaries { get; } = [];

    [ObservableProperty]
    private PoolParameterOption? _selectedParameter;

    [ObservableProperty]
    private string? _selectedExperimental;

    [ObservableProperty]
    private string? _selectedReference;

    [ObservableProperty]
    private bool _showInteractionP = true;

    [ObservableProperty]
    private ForestPlotData? _plotData;

    [ObservableProperty]
    private string? _errorMessage;

    public string Eyebrow => DatasetKindText;

    public string Title => PlotData is { } data
        ? $"{ParameterDisplay.Name(data.ParameterCode, data.ParameterName)}（{data.ParameterCode}）森林图"
        : "森林图";

    public string Subtitle => PlotData is { } data
        ? $"{data.ParameterName} · PARAMCD = {data.ParameterCode} · {data.ComparisonLabel}"
        : IsSupported
            ? "选择分析参数与试验组 / 参照组后自动生成"
            : "需要包含 USUBJID、PARAMCD、数值型 AVAL、CNSR 及治疗组变量的 ADTTE 数据集（亚组变量可来自 ADSL）";

    public string TotalText => PlotData is { } data
        ? data.TotalSubjects.ToString(CultureInfo.InvariantCulture)
        : "—";

    public string TotalSub => PlotData is { } data
        ? string.Create(CultureInfo.InvariantCulture, $"试验组 {data.ExperimentalSubjects} 例 · 参照组 {data.ReferenceSubjects} 例")
        : string.Empty;

    public string EventsText => PlotData is { } data
        ? data.TotalEvents.ToString(CultureInfo.InvariantCulture)
        : "—";

    public string EventsSub => PlotData is { } data
        ? string.Create(CultureInfo.InvariantCulture, $"试验组 {data.Overall.ExperimentalEvents} 事件 · 参照组 {data.Overall.ReferenceEvents} 事件")
        : string.Empty;

    public string HazardRatioText => PlotData is { } data
        ? data.Overall.IsEstimable
            ? ForestPlotData.FormatRatio(data.Overall.HazardRatio!.Value)
            : ForestPlotData.NotEstimable
        : "—";

    public string HazardRatioSub => PlotData is { } data
        ? data.Overall.IsEstimable
            ? $"95% CI {ForestPlotData.FormatCi(data.Overall)}"
            : "事件数不足，无法估计 95% CI"
        : string.Empty;

    public string LogRankText => PlotData is { } data
        ? ForestPlotData.FormatP(data.Overall.LogRankP)
        : "—";

    public string LogRankSub => PlotData is { } data
        ? data.HasSubgroups
            ? string.Create(CultureInfo.InvariantCulture, $"Peto 单步法 · {data.DimensionCount} 个亚组维度")
            : "Peto 单步法 · 总体比较"
        : string.Empty;

    public string FooterLeft => ShowInteractionP
        ? "悬停任一行查看事件数、风险比与交互作用检验明细；虚线为 HR = 1。"
        : "悬停任一行查看事件数、风险比与检验明细；虚线为 HR = 1。";

    public string FooterRight => PlotData is { } data
        ? $"数据源 {data.DatasetName}"
          + (data.SubgroupDatasetName is { } source ? $"（亚组变量来自 {source}）" : string.Empty)
          + $" · 按 {data.GroupVariable} 分组 · {data.TotalSubjects} 例受试者"
          + (data.ExcludedCount > 0 ? $" · 剔除缺失记录 {data.ExcludedCount} 条" : string.Empty)
          + FilterSuffix
        : string.Empty;

    public string EmptyLabel => ErrorMessage ?? "暂无可展示的森林图数据";

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>Logical canvas width used for SVG/HTML export.</summary>
    public double ExportWidth => 1200d;

    /// <summary>Chart body height used for export: fits every row at the chart's maximum row height plus axis labels.</summary>
    public double ExportChartHeight
    {
        get
        {
            if (PlotData is not { } data)
            {
                return 260d;
            }

            double units = 0d;
            foreach (var row in data.Rows)
            {
                units += row.IsHeader ? 0.84d : 1d;
            }

            return Math.Ceiling(104d + units * 36d);
        }
    }

    /// <summary>Suggested file name (without extension) for exported files.</summary>
    public string ExportBaseFileName => PlotData is { } data
        ? $"{data.DatasetName}_{data.ParameterCode}_森林图"
        : "森林图";

    /// <summary>Snapshot of the on-screen header, KPI cards, summary chips and footer used to wrap exported charts.</summary>
    public ChartExportInfo BuildExportInfo() => new()
    {
        Eyebrow = Eyebrow,
        Title = Title,
        Subtitle = Subtitle,
        Metrics =
        [
            new ChartExportMetric("受试者数", TotalText, "例", TotalSub),
            new ChartExportMetric("事件数", EventsText, "例", EventsSub),
            new ChartExportMetric("风险比 (HR)", HazardRatioText, null, HazardRatioSub),
            new ChartExportMetric("Log-rank P", LogRankText, null, LogRankSub),
        ],
        GroupNotes = Summaries
            .Select(s => new ChartExportGroupNote(s.Name, s.DetailText, HexColor(s.DotBrush)))
            .ToList(),
        Footer = FooterLeft,
        Source = FooterRight,
    };

    private static string HexColor(IBrush brush)
        => brush is ISolidColorBrush solid
            ? $"#{solid.Color.R:X2}{solid.Color.G:X2}{solid.Color.B:X2}"
            : "#64748B";

    partial void OnSelectedParameterChanged(PoolParameterOption? value)
        => LoadParameter(value?.Code ?? "OS");

    partial void OnSelectedExperimentalChanged(string? value)
    {
        if (!_syncingGroups)
        {
            Rebuild();
        }
    }

    partial void OnSelectedReferenceChanged(string? value)
    {
        if (!_syncingGroups)
        {
            Rebuild();
        }
    }

    partial void OnShowInteractionPChanged(bool value) => OnPropertyChanged(nameof(FooterLeft));

    partial void OnPlotDataChanged(ForestPlotData? value) => NotifyDerived();

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(EmptyLabel));
        OnPropertyChanged(nameof(HasError));
    }

    /// <summary>
    /// Replaces the source tables after a cohort filter or grouping-variable change and rebuilds the chart while keeping
    /// the current parameter and arm selection when they are still available.
    /// </summary>
    public void UpdateCohort(XptTable table, XptTable? subgroupTable, string? groupVariable, string? filterDescription)
    {
        if (ReferenceEquals(_table, table)
            && ReferenceEquals(_subgroupTable, subgroupTable)
            && string.Equals(GroupVariable, groupVariable, StringComparison.OrdinalIgnoreCase)
            && string.Equals(_filterDescription, filterDescription, StringComparison.Ordinal))
        {
            return;
        }

        _table = table;
        _subgroupTable = subgroupTable;
        GroupVariable = groupVariable;
        FilterDescription = filterDescription;
        LoadParameter(SelectedParameter?.Code ?? "OS");
    }

    private void LoadParameter(string code)
    {
        if (_table is null || !IsSupported)
        {
            return;
        }

        var previousExperimental = SelectedExperimental;
        var previousReference = SelectedReference;
        var result = ForestBuilder.Build(_table, new ForestRequest(code, null, null, GroupVariable), _subgroupTable);
        _syncingGroups = true;
        try
        {
            GroupOptions.Clear();
            if (result.Data is { } data)
            {
                foreach (var group in data.Groups)
                {
                    GroupOptions.Add(group);
                }

                SelectedExperimental = GroupOptions.FirstOrDefault(g => string.Equals(g, previousExperimental, StringComparison.OrdinalIgnoreCase))
                    ?? data.ExperimentalGroup;
                SelectedReference = GroupOptions.FirstOrDefault(g => string.Equals(g, previousReference, StringComparison.OrdinalIgnoreCase))
                    ?? data.ReferenceGroup;
            }
            else
            {
                SelectedExperimental = null;
                SelectedReference = null;
            }
        }
        finally
        {
            _syncingGroups = false;
        }

        if (result.Data is { } built
            && (!string.Equals(SelectedExperimental, built.ExperimentalGroup, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(SelectedReference, built.ReferenceGroup, StringComparison.OrdinalIgnoreCase)))
        {
            Rebuild();
            return;
        }

        ApplyResult(result);
    }

    private void Rebuild()
    {
        if (_table is null || !IsSupported)
        {
            return;
        }

        var code = SelectedParameter?.Code ?? "OS";
        var result = ForestBuilder.Build(
            _table,
            new ForestRequest(code, SelectedExperimental, SelectedReference, GroupVariable),
            _subgroupTable);
        ApplyResult(result);
    }

    private void ApplyResult(ForestBuildResult result)
    {
        ErrorMessage = result.IsSuccess ? null : result.Error;
        PlotData = result.Data;
        RefreshSummaries(result.Data);
    }

    private void RefreshSummaries(ForestPlotData? data)
    {
        Summaries.Clear();
        if (data is null)
        {
            return;
        }

        var overall = data.Overall;
        Summaries.Add(new ForestSummaryChip
        {
            Name = $"试验组 {data.ExperimentalGroup}",
            DetailText = string.Create(CultureInfo.InvariantCulture, $"{overall.ExperimentalTotal} 例 · {overall.ExperimentalEvents} 事件"),
            DotBrush = new ImmutableSolidColorBrush(s_experimentalColor),
        });
        Summaries.Add(new ForestSummaryChip
        {
            Name = $"参照组 {data.ReferenceGroup}",
            DetailText = string.Create(CultureInfo.InvariantCulture, $"{overall.ReferenceTotal} 例 · {overall.ReferenceEvents} 事件"),
            DotBrush = new ImmutableSolidColorBrush(s_referenceColor),
        });
        foreach (var dimension in data.Dimensions)
        {
            Summaries.Add(new ForestSummaryChip
            {
                Name = dimension.Title,
                DetailText = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{dimension.Strata.Count} 个亚组 · 交互作用 P = {ForestPlotData.FormatP(dimension.InteractionP)}"),
                DotBrush = new ImmutableSolidColorBrush(s_dimensionColor),
            });
        }
    }

    private void NotifyDerived()
    {
        OnPropertyChanged(nameof(Eyebrow));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(TotalSub));
        OnPropertyChanged(nameof(EventsText));
        OnPropertyChanged(nameof(EventsSub));
        OnPropertyChanged(nameof(HazardRatioText));
        OnPropertyChanged(nameof(HazardRatioSub));
        OnPropertyChanged(nameof(LogRankText));
        OnPropertyChanged(nameof(LogRankSub));
        OnPropertyChanged(nameof(FooterLeft));
        OnPropertyChanged(nameof(FooterRight));
        OnPropertyChanged(nameof(EmptyLabel));
        OnPropertyChanged(nameof(ExportChartHeight));
        OnPropertyChanged(nameof(ExportBaseFileName));
    }
}
