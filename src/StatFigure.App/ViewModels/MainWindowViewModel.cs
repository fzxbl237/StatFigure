using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StatFigure.Core.Adam;
using StatFigure.Core.Xpt;

namespace StatFigure.App.ViewModels;

/// <summary>Shell view model: loaded dataset, chart catalog selection and the active chart view model.</summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly Dictionary<string, PlannedChartViewModel> _plannedViews = new(StringComparer.Ordinal);
    private PoolPlotViewModel? _poolPlot;
    private KmChartViewModel? _kmPlot;
    private WaterfallChartViewModel? _waterfallPlot;
    private SpiderChartViewModel? _spiderPlot;
    private ForestChartViewModel? _forestPlot;
    private BoxChartViewModel? _boxPlot;
    private LoadedDatasetFile? _markerSource;
    private XptTable? _primaryTable;
    private XptTable? _waterfallTable;
    private XptTable? _responseTable;
    private XptTable? _subgroupTable;

    public MainWindowViewModel()
    {
        foreach (var descriptor in ChartCatalog.Slots)
        {
            ChartSlots.Add(new ChartSlotViewModel(descriptor));
        }

        Cohort.CohortChanged += (_, _) => ApplyCohort();
        SelectSlot(ChartSlots[0]);
    }

    /// <summary>Sidebar cohort filter (Excel-style conditions) and grouping-variable selector shared by all charts.</summary>
    public CohortViewModel Cohort { get; } = new();

    public ObservableCollection<ChartSlotViewModel> ChartSlots { get; } = [];

    /// <summary>All XPT files parsed in the current load (primary, marker source and other selected files).</summary>
    public ObservableCollection<DatasetFileItem> LoadedDatasets { get; } = [];

    [ObservableProperty]
    private DatasetSummary? _dataset;

    [ObservableProperty]
    private ChartSlotViewModel? _selectedSlot;

    /// <summary>The active chart view model; its type selects the view through DataTemplates in App.axaml.</summary>
    [ObservableProperty]
    private object? _currentChart;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _busyText = "正在解析文件…";

    [ObservableProperty]
    private string? _errorMessage;

    public bool HasDataset => Dataset is not null;

    public bool HasCurrentChart => CurrentChart is not null;

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    public bool HasLoadedDatasetList => LoadedDatasets.Count > 1;

    public string LoadedDatasetCountText => LoadedDatasets.Count > 1
        ? string.Create(CultureInfo.InvariantCulture, $"{LoadedDatasets.Count} 个文件")
        : string.Empty;

    public bool HasMarkerSource => _markerSource is not null;

    public string MarkerSourceChipText => _markerSource is null
        ? string.Empty
        : $"+ {AdamDatasetDetector.ShortName(_markerSource.Kind)} 标记";

    public string DatasetFileName => Dataset?.FileName ?? string.Empty;

    public string DatasetLabel => Dataset?.Label ?? string.Empty;

    public string DatasetBadge => Dataset?.Badge ?? string.Empty;

    public string DatasetKindDisplay => Dataset?.KindDisplay ?? string.Empty;

    public string DatasetShapeText => Dataset?.ShapeText ?? string.Empty;

    public string DatasetRowCountText => Dataset?.RowCount.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    public string DatasetColumnCountText => Dataset?.ColumnCount.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    public string DatasetSizeText => Dataset?.SizeText ?? string.Empty;

    partial void OnDatasetChanged(DatasetSummary? value)
    {
        OnPropertyChanged(nameof(HasDataset));
        OnPropertyChanged(nameof(DatasetFileName));
        OnPropertyChanged(nameof(DatasetLabel));
        OnPropertyChanged(nameof(DatasetBadge));
        OnPropertyChanged(nameof(DatasetKindDisplay));
        OnPropertyChanged(nameof(DatasetShapeText));
        OnPropertyChanged(nameof(DatasetRowCountText));
        OnPropertyChanged(nameof(DatasetColumnCountText));
        OnPropertyChanged(nameof(DatasetSizeText));
    }

    partial void OnCurrentChartChanged(object? value) => OnPropertyChanged(nameof(HasCurrentChart));

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [RelayCommand]
    private void DismissError() => ErrorMessage = null;

    /// <summary>Switches the main workspace to a catalog slot.</summary>
    public void SelectSlot(ChartSlotViewModel slot)
    {
        foreach (var item in ChartSlots)
        {
            item.IsSelected = ReferenceEquals(item, slot);
        }

        SelectedSlot = slot;

        if (slot.Id == ChartCatalog.PoolPlotId)
        {
            CurrentChart = _poolPlot;
            return;
        }

        if (slot.Id == ChartCatalog.KmPlotId)
        {
            CurrentChart = _kmPlot;
            return;
        }

        if (slot.Id == ChartCatalog.WaterfallPlotId)
        {
            CurrentChart = _waterfallPlot;
            return;
        }

        if (slot.Id == ChartCatalog.SpiderPlotId)
        {
            CurrentChart = _spiderPlot;
            return;
        }

        if (slot.Id == ChartCatalog.ForestPlotId)
        {
            CurrentChart = _forestPlot;
            return;
        }

        if (slot.Id == ChartCatalog.BoxPlotId)
        {
            CurrentChart = _boxPlot;
            return;
        }

        if (!_plannedViews.TryGetValue(slot.Id, out var planned))
        {
            planned = new PlannedChartViewModel(slot);
            _plannedViews[slot.Id] = planned;
        }

        CurrentChart = planned;
    }

    /// <summary>
    /// Parses the selected XPT files off the UI thread, pairs an ADTTE primary with an ADRS marker source and shows
    /// the pool plot. Unreadable files are skipped without discarding the valid ones.
    /// </summary>
    public async Task LoadFilesAsync(IReadOnlyList<string> paths)
    {
        if (IsBusy || paths.Count == 0)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        BusyText = paths.Count == 1
            ? $"正在解析 {Path.GetFileName(paths[0])}…"
            : string.Create(CultureInfo.InvariantCulture, $"正在解析 {paths.Count} 个文件…");

        try
        {
            var stopwatch = Stopwatch.StartNew();
            var result = await Task.Run(() => DatasetBundleLoader.Load(paths));
            stopwatch.Stop();

            var bundle = result.Bundle;
            if (bundle is null)
            {
                ErrorMessage = DescribeAllFailed(result.Skipped);
                return;
            }

            var primary = bundle.Primary;
            var table = primary.Table;
            var kind = primary.Kind;
            var fileInfo = new FileInfo(primary.FilePath);
            var summary = new DatasetSummary
            {
                FileName = fileInfo.Name,
                FilePath = fileInfo.FullName,
                SizeText = FormatSize(fileInfo.Length),
                TableName = table.Name,
                Label = string.IsNullOrWhiteSpace(table.Label) ? table.Name : table.Label,
                RowCount = table.RowCount,
                ColumnCount = table.Variables.Count,
                Kind = kind,
                KindDisplay = AdamDatasetDetector.DisplayName(kind),
                Badge = AdamDatasetDetector.ShortName(kind),
                ParseMilliseconds = stopwatch.Elapsed.TotalMilliseconds,
                Table = table,
            };

            Dataset = summary;
            _markerSource = bundle.MarkerSource;
            LoadedDatasets.Clear();
            foreach (var file in bundle.Files)
            {
                LoadedDatasets.Add(DatasetFileItem.From(file));
            }

            NotifyLoadedDatasetsChanged();

            _primaryTable = table;
            _waterfallTable = bundle.WaterfallTable;
            _responseTable = bundle.ResponseTable;
            _subgroupTable = bundle.SubgroupTable;
            Cohort.Load(table, bundle.WaterfallTable, bundle.ResponseTable, bundle.SubgroupTable);

            _poolPlot = new PoolPlotViewModel(table, kind, bundle.ResponseTable);
            _kmPlot = new KmChartViewModel(table, kind);
            _waterfallPlot = new WaterfallChartViewModel(
                bundle.WaterfallTable ?? table,
                bundle.WaterfallSource?.Kind ?? kind,
                bundle.ResponseTable);
            _spiderPlot = new SpiderChartViewModel(
                bundle.WaterfallTable ?? table,
                bundle.WaterfallSource?.Kind ?? kind,
                bundle.ResponseTable);
            _forestPlot = new ForestChartViewModel(table, kind, bundle.SubgroupTable);
            _boxPlot = new BoxChartViewModel(table, kind);

            UpdateSlotStates();

            var poolSlot = ChartSlots[0];
            var waterfallSlot = ChartSlots.FirstOrDefault(s => s.Id == ChartCatalog.WaterfallPlotId);
            var boxSlot = ChartSlots.FirstOrDefault(s => s.Id == ChartCatalog.BoxPlotId);
            if (kind == AdamDatasetKind.Adtte)
            {
                SelectSlot(poolSlot);
            }
            else if (_waterfallPlot.IsSupported && waterfallSlot is not null)
            {
                SelectSlot(waterfallSlot);
            }
            else if (_boxPlot.IsSupported && boxSlot is not null)
            {
                SelectSlot(boxSlot);
            }
            else
            {
                SelectSlot(poolSlot);
            }

            if (result.Skipped.Count > 0)
            {
                ErrorMessage = DescribeSkipped(result.Skipped);
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"解析文件时出现意外错误：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Re-applies the sidebar filter and grouping variable to every chart: resolves the filtered tables, updates the
    /// six chart view models (which rebuild their data) and refreshes the sidebar slot badges.
    /// </summary>
    private void ApplyCohort()
    {
        if (_primaryTable is null)
        {
            return;
        }

        var primary = _primaryTable;
        var waterfall = _waterfallTable is not null && !ReferenceEquals(_waterfallTable, primary) ? _waterfallTable : primary;
        var response = _responseTable is not null && !ReferenceEquals(_responseTable, primary) ? _responseTable : null;
        var subgroup = _subgroupTable is not null && !ReferenceEquals(_subgroupTable, primary) ? _subgroupTable : null;

        var tables = new List<XptTable?> { primary };
        AddDistinct(tables, waterfall);
        AddDistinct(tables, response);
        AddDistinct(tables, subgroup);

        var selection = Cohort.Apply(tables);
        XptTable? Map(XptTable? source)
        {
            if (source is null)
            {
                return null;
            }

            var index = tables.IndexOf(source);
            return index >= 0 ? selection.Tables[index] : source;
        }

        var filteredPrimary = Map(primary) ?? primary;
        var filteredWaterfall = Map(waterfall) ?? waterfall;
        var groupVariable = Cohort.SelectedGroupVariable?.Value;
        var filterDescription = Cohort.FilterDescription;

        _poolPlot?.UpdateCohort(filteredPrimary, Map(response), groupVariable, filterDescription);
        _kmPlot?.UpdateCohort(filteredPrimary, groupVariable, filterDescription);
        _waterfallPlot?.UpdateCohort(filteredWaterfall, Map(response), groupVariable, filterDescription);
        _spiderPlot?.UpdateCohort(filteredWaterfall, Map(response), groupVariable, filterDescription);
        _forestPlot?.UpdateCohort(filteredPrimary, Map(subgroup), groupVariable, filterDescription);
        _boxPlot?.UpdateCohort(filteredPrimary, groupVariable, filterDescription);

        UpdateSlotStates();
    }

    private static void AddDistinct(List<XptTable?> tables, XptTable? table)
    {
        if (table is not null && !tables.Any(t => ReferenceEquals(t, table)))
        {
            tables.Add(table);
        }
    }

    /// <summary>Refreshes the sidebar chart-slot badges from the current chart data (after load, filtering or regrouping).</summary>
    private void UpdateSlotStates()
    {
        var poolSlot = ChartSlots[0];
        var kmSlot = ChartSlots.FirstOrDefault(s => s.Id == ChartCatalog.KmPlotId);
        var waterfallSlot = ChartSlots.FirstOrDefault(s => s.Id == ChartCatalog.WaterfallPlotId);
        var spiderSlot = ChartSlots.FirstOrDefault(s => s.Id == ChartCatalog.SpiderPlotId);
        var forestSlot = ChartSlots.FirstOrDefault(s => s.Id == ChartCatalog.ForestPlotId);
        var boxSlot = ChartSlots.FirstOrDefault(s => s.Id == ChartCatalog.BoxPlotId);
        var kind = Dataset?.Kind ?? AdamDatasetKind.Adtte;

        if (kind == AdamDatasetKind.Adtte)
        {
            poolSlot.MarkReady(_poolPlot?.PlotData is { } pool
                ? $"{pool.ParameterCode} · {pool.Subjects.Count} 例受试者"
                : "ADTTE · 已就绪");
            if (kmSlot is not null)
            {
                kmSlot.MarkReady(_kmPlot?.PlotData is { } km ? $"{km.ParameterCode} · {km.Groups.Count} 组比较" : "ADTTE · 已就绪");
            }
        }
        else
        {
            poolSlot.ResetState();
            kmSlot?.ResetState();
        }

        if (_waterfallPlot is { IsSupported: true, PlotData: { } waterfall })
        {
            waterfallSlot?.MarkReady($"{waterfall.ParameterCode} · {waterfall.Subjects.Count} 例");
        }
        else
        {
            waterfallSlot?.ResetState();
        }

        if (_spiderPlot is { IsSupported: true, PlotData: { } spider })
        {
            spiderSlot?.MarkReady($"{spider.ParameterCode} · {spider.Subjects.Count} 例");
        }
        else
        {
            spiderSlot?.ResetState();
        }

        if (_forestPlot is { IsSupported: true, PlotData: { } forest })
        {
            forestSlot?.MarkReady(forest.HasSubgroups
                ? string.Create(CultureInfo.InvariantCulture, $"{forest.ParameterCode} · {forest.DimensionCount} 个亚组维度")
                : $"{forest.ParameterCode} · 总体比较");
        }
        else
        {
            forestSlot?.ResetState();
        }

        if (_boxPlot is { IsSupported: true, PlotData: { } box })
        {
            boxSlot?.MarkReady(string.Create(CultureInfo.InvariantCulture, $"{box.ParameterCode} · {box.Groups.Count} 组 · {box.TotalObservations} 条"));
        }
        else
        {
            boxSlot?.ResetState();
        }
    }

    private void NotifyLoadedDatasetsChanged()
    {
        OnPropertyChanged(nameof(HasLoadedDatasetList));
        OnPropertyChanged(nameof(LoadedDatasetCountText));
        OnPropertyChanged(nameof(HasMarkerSource));
        OnPropertyChanged(nameof(MarkerSourceChipText));
    }

    private static string DescribeAllFailed(IReadOnlyList<SkippedDatasetFile> skipped)
    {
        if (skipped.Count == 0)
        {
            return "未选择可读取的 XPT 文件。";
        }

        if (skipped.Count == 1)
        {
            return $"无法解析 {skipped[0].FileName}：{skipped[0].Message}";
        }

        return "所选文件均无法解析：" + string.Join("；", skipped.Select(s => $"{s.FileName}：{s.Message}"));
    }

    private static string DescribeSkipped(IReadOnlyList<SkippedDatasetFile> skipped)
        => string.Create(CultureInfo.InvariantCulture, $"已加载数据，但跳过 {skipped.Count} 个无法读取的文件：")
           + string.Join("；", skipped.Select(s => $"{s.FileName}（{s.Message}）"));

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{bytes} B");
        }

        if (bytes < 1024 * 1024)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024d:0.0} KB");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024d):0.00} MB");
    }
}
