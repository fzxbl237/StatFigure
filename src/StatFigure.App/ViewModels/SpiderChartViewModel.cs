using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using StatFigure.Charts;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Adam;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Spider;
using StatFigure.Core.Xpt;

namespace StatFigure.App.ViewModels;

/// <summary>One response-category chip above the spider chart: colour, name, count and percentage.</summary>
public sealed class SpiderResponseSummary
{
    public required string Name { get; init; }

    public required string CountText { get; init; }

    public required IBrush DotBrush { get; init; }
}

/// <summary>Treatment-group option for the spider plot; a <see langword="null"/> value means all groups.</summary>
public sealed class SpiderGroupOption
{
    public SpiderGroupOption(string label, string? value = null)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public string? Value { get; }
}

/// <summary>Drives the spider view: parameter and group selection, toggles, KPI numbers and chart data.</summary>
public sealed partial class SpiderChartViewModel : ObservableObject
{
    private XptTable? _table;
    private XptTable? _responseTable;
    private bool _syncingGroups;
    private string? _filterDescription;

    public SpiderChartViewModel(XptTable table, AdamDatasetKind kind, XptTable? responseTable = null)
    {
        _table = table;
        _responseTable = responseTable;
        DatasetName = table.Name;
        DatasetKindText = AdamDatasetDetector.DisplayName(kind);
        IsSupported = SpiderBuilder.CanBuild(table);

        if (!IsSupported)
        {
            var probe = SpiderBuilder.Build(table, new SpiderRequest("SUMDIAM"));
            UnsupportedMessage = probe.Error ?? "当前数据集不包含蜘蛛图所需变量。";
            Parameters = [];
            return;
        }

        Parameters = new ObservableCollection<PoolParameterOption>(SpiderBuilder.ListParameters(table));
        if (Parameters.Count == 0)
        {
            IsSupported = false;
            var probe = SpiderBuilder.Build(table, new SpiderRequest("SUMDIAM"));
            UnsupportedMessage = probe.Error ?? "当前数据集没有可用于蜘蛛图的纵向肿瘤评估记录。";
            return;
        }

        _selectedParameter = Parameters.FirstOrDefault(p => p.Code.Equals("SUMDIAM", StringComparison.OrdinalIgnoreCase))
            ?? Parameters.FirstOrDefault();
        LoadParameter(_selectedParameter?.Code ?? "SUMDIAM");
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

    /// <summary>False when the loaded dataset cannot drive a spider plot; the view then shows <see cref="UnsupportedMessage"/>.</summary>
    public bool IsSupported { get; private set; }

    public string UnsupportedMessage { get; } = string.Empty;

    public ObservableCollection<PoolParameterOption> Parameters { get; }

    public ObservableCollection<SpiderGroupOption> Groups { get; } = [];

    /// <summary>Response-category chips shown between the KPI cards and the chart.</summary>
    public ObservableCollection<SpiderResponseSummary> ResponseSummaries { get; } = [];

    [ObservableProperty]
    private PoolParameterOption? _selectedParameter;

    [ObservableProperty]
    private SpiderGroupOption? _selectedGroup;

    [ObservableProperty]
    private bool _showThresholds = true;

    [ObservableProperty]
    private SpiderPlotData? _plotData;

    [ObservableProperty]
    private string? _errorMessage;

    public string Eyebrow => DatasetKindText;

    public string Title => PlotData is { } data
        ? $"{ParameterDisplay.Name(data.ParameterCode, data.ParameterName)}（{data.ParameterCode}）蜘蛛图"
        : "蜘蛛图";

    public string Subtitle => PlotData is { } data
        ? $"{data.ParameterName} · PARAMCD = {data.ParameterCode} · 按 {data.GroupVariable} 分组"
        : IsSupported
            ? "选择分析参数与治疗组后自动生成"
            : "需要包含 USUBJID、PARAMCD、VISIT / AVISIT、AVAL、ADY（或 ADT）及 BASE / CHG / PCHG 的 ADTR 数据集";

    public string TotalText => PlotData?.Subjects.Count.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string TotalSub => PlotData is { } data
        ? data.IsFiltered
            ? string.Create(CultureInfo.InvariantCulture, $"筛选 {data.GroupFilter} · 全部 {data.TotalSubjectCount} 例")
            : "当前参数下的可评估受试者"
        : string.Empty;

    public string FollowUpText => PlotData is { } data
        ? SpiderPlotData.FormatDay(data.MaxTimeDays)
        : "—";

    public string FollowUpSub => PlotData is { } data
        ? data.MinAssessments == data.MaxAssessments
            ? string.Create(CultureInfo.InvariantCulture, $"基线后 {data.AssessmentCount} 个评估点 · 每例 {data.MinAssessments} 次")
            : string.Create(CultureInfo.InvariantCulture, $"基线后 {data.AssessmentCount} 个评估点 · 每例 {data.MinAssessments}–{data.MaxAssessments} 次")
        : string.Empty;

    public string ResponderText => PlotData is { } data
        ? (data.CountCategory(ResponseCategory.CompleteResponse) + data.CountCategory(ResponseCategory.PartialResponse))
            .ToString(CultureInfo.InvariantCulture)
        : "—";

    public string ResponderSub => PlotData is { } data
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"CR {data.CountCategory(ResponseCategory.CompleteResponse)} 例 · PR {data.CountCategory(ResponseCategory.PartialResponse)} 例")
        : string.Empty;

    public string MedianText => PlotData is { } data
        ? SpiderPlotData.FormatPercent(data.MedianBestPercentChange)
        : "—";

    public string RangeText => PlotData is { } data && data.Subjects.Count > 0
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"范围 {SpiderPlotData.FormatPercent(data.MinBestPercentChange)} – {SpiderPlotData.FormatPercent(data.MaxBestPercentChange)}")
        : string.Empty;

    public string FooterLeft => ShowThresholds
        ? "悬停折线或节点查看受试者评估明细；虚线为 RECIST 阈值（-30% / +20%）。"
        : "悬停折线或节点查看受试者评估明细。";

    public string FooterRight => PlotData is { } data
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"数据源 {data.DatasetName} · 按 {data.GroupVariable} 分组 · {data.Subjects.Count} 例受试者")
          + (data.IsFiltered ? $"（共 {data.TotalSubjectCount} 例）" : string.Empty)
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
        ? $"{data.DatasetName}_{data.ParameterCode}_蜘蛛图" + (data.IsFiltered ? $"_{data.GroupFilter}" : string.Empty)
        : "蜘蛛图";

    /// <summary>Snapshot of the on-screen header, KPI cards, response chips and footer used to wrap exported charts.</summary>
    public ChartExportInfo BuildExportInfo() => new()
    {
        Eyebrow = Eyebrow,
        Title = Title,
        Subtitle = Subtitle,
        Metrics =
        [
            new ChartExportMetric("受试者数", TotalText, "例", TotalSub),
            new ChartExportMetric("最长随访", FollowUpText, "天", FollowUpSub),
            new ChartExportMetric("缓解（CR + PR）", ResponderText, "例", ResponderSub),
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

    partial void OnSelectedParameterChanged(PoolParameterOption? value)
        => LoadParameter(value?.Code ?? "SUMDIAM");

    partial void OnSelectedGroupChanged(SpiderGroupOption? value)
    {
        if (!_syncingGroups)
        {
            Rebuild();
        }
    }

    partial void OnShowThresholdsChanged(bool value) => OnPropertyChanged(nameof(FooterLeft));

    partial void OnPlotDataChanged(SpiderPlotData? value) => NotifyDerived();

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(EmptyLabel));
        OnPropertyChanged(nameof(HasError));
    }

    /// <summary>
    /// Replaces the source tables after a cohort filter or grouping-variable change and rebuilds the chart while keeping
    /// the current parameter and group filter when they are still available.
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
        LoadParameter(SelectedParameter?.Code ?? "SUMDIAM");
    }

    private void LoadParameter(string code)
    {
        if (_table is null || !IsSupported)
        {
            return;
        }

        var previousGroup = SelectedGroup?.Value;
        var result = SpiderBuilder.Build(_table, new SpiderRequest(code, null, GroupVariable), _responseTable);
        _syncingGroups = true;
        try
        {
            Groups.Clear();
            Groups.Add(new SpiderGroupOption("全部治疗组"));
            if (result.Data is { } all)
            {
                foreach (var group in all.Groups)
                {
                    Groups.Add(new SpiderGroupOption(group, group));
                }
            }

            SelectedGroup = Groups.FirstOrDefault(g => string.Equals(g.Value, previousGroup, StringComparison.OrdinalIgnoreCase))
                ?? Groups[0];
        }
        finally
        {
            _syncingGroups = false;
        }

        if (SelectedGroup?.Value is not null)
        {
            Rebuild();
            return;
        }

        ErrorMessage = result.IsSuccess ? null : result.Error;
        PlotData = result.Data;
        RefreshResponseSummaries(result.Data);
    }

    private void Rebuild()
    {
        if (_table is null || !IsSupported)
        {
            return;
        }

        var code = SelectedParameter?.Code ?? "SUMDIAM";
        var group = SelectedGroup?.Value;
        var result = SpiderBuilder.Build(_table, new SpiderRequest(code, group, GroupVariable), _responseTable);
        ErrorMessage = result.IsSuccess ? null : result.Error;
        PlotData = result.Data;
        RefreshResponseSummaries(result.Data);
    }

    private void RefreshResponseSummaries(SpiderPlotData? data)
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
            ResponseSummaries.Add(new SpiderResponseSummary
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
        OnPropertyChanged(nameof(TotalSub));
        OnPropertyChanged(nameof(FollowUpText));
        OnPropertyChanged(nameof(FollowUpSub));
        OnPropertyChanged(nameof(ResponderText));
        OnPropertyChanged(nameof(ResponderSub));
        OnPropertyChanged(nameof(MedianText));
        OnPropertyChanged(nameof(RangeText));
        OnPropertyChanged(nameof(FooterLeft));
        OnPropertyChanged(nameof(FooterRight));
        OnPropertyChanged(nameof(EmptyLabel));
    }
}
