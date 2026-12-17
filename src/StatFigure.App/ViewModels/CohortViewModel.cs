using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StatFigure.Core.Xpt;

namespace StatFigure.App.ViewModels;

/// <summary>How an operator consumes its input values.</summary>
public enum CohortValueMode
{
    None,
    Single,
    Range,
    ValueList,
}

/// <summary>One operator choice in the filter panel.</summary>
public sealed record CohortOperatorOption(string Label, FilterOperator Operator, CohortValueMode ValueMode);

/// <summary>One distinct value of the selected filter column with a checkbox (Excel-style value list).</summary>
public sealed partial class CohortValueItem : ObservableObject
{
    public CohortValueItem(string value, int count)
    {
        Value = value;
        Count = count;
    }

    public string Value { get; }

    public int Count { get; }

    public string Label => string.Create(CultureInfo.InvariantCulture, $"{Value}（{Count} 行）");

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>One active filter condition shown as a removable chip in the sidebar.</summary>
public sealed class CohortConditionItem
{
    public required CohortCondition Condition { get; init; }

    public required string Label { get; init; }
}

/// <summary>Grouping-variable choice; a <see langword="null"/> value means auto-detect the treatment variable.</summary>
public sealed class GroupVariableOption
{
    public GroupVariableOption(string label, string? value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public string? Value { get; }
}

/// <summary>
/// Drives the sidebar "人群筛选" panel (Excel-style column filters combined with AND) and the "分组变量" selector.
/// Raises <see cref="CohortChanged"/> whenever a condition is added/removed or the grouping variable changes so the
/// shell can rebuild every chart on the resulting population.
/// </summary>
public sealed partial class CohortViewModel : ObservableObject
{
    private static readonly CohortOperatorOption[] TextOperators =
    [
        new("属于所选值（可多选）", FilterOperator.In, CohortValueMode.ValueList),
        new("不属于所选值", FilterOperator.NotIn, CohortValueMode.ValueList),
        new("包含", FilterOperator.Contains, CohortValueMode.Single),
        new("不包含", FilterOperator.NotContains, CohortValueMode.Single),
        new("等于", FilterOperator.Equals, CohortValueMode.Single),
        new("不等于", FilterOperator.NotEquals, CohortValueMode.Single),
        new("为空（缺失）", FilterOperator.IsMissing, CohortValueMode.None),
        new("非空", FilterOperator.IsNotMissing, CohortValueMode.None),
    ];

    private static readonly CohortOperatorOption[] NumericOperators =
    [
        new("介于（含边界）", FilterOperator.Between, CohortValueMode.Range),
        new("等于", FilterOperator.Equals, CohortValueMode.Single),
        new("不等于", FilterOperator.NotEquals, CohortValueMode.Single),
        new("大于", FilterOperator.GreaterThan, CohortValueMode.Single),
        new("大于等于", FilterOperator.GreaterOrEqual, CohortValueMode.Single),
        new("小于", FilterOperator.LessThan, CohortValueMode.Single),
        new("小于等于", FilterOperator.LessOrEqual, CohortValueMode.Single),
        new("为空（缺失）", FilterOperator.IsMissing, CohortValueMode.None),
        new("非空", FilterOperator.IsNotMissing, CohortValueMode.None),
    ];

    private readonly CohortFilter _filter = new();
    private readonly List<XptTable> _filterSources = [];
    private bool _suppress;
    private string _columnRangeHint = string.Empty;

    /// <summary>Raised after a condition is added/removed/cleared or the grouping variable changes.</summary>
    public event EventHandler? CohortChanged;

    /// <summary>Columns available for filtering (primary dataset first, then ADSL / ADTR / ADRS extras).</summary>
    public ObservableCollection<CohortColumnOption> Columns { get; } = [];

    public ObservableCollection<CohortOperatorOption> Operators { get; } = [];

    /// <summary>Distinct values of the selected column shown as checkboxes for In / NotIn operators.</summary>
    public ObservableCollection<CohortValueItem> DistinctValues { get; } = [];

    /// <summary>Active filter conditions (combined with AND).</summary>
    public ObservableCollection<CohortConditionItem> Conditions { get; } = [];

    /// <summary>Grouping variable choices for the charts; the first option auto-detects TRTP etc.</summary>
    public ObservableCollection<GroupVariableOption> GroupVariables { get; } = [];

    [ObservableProperty]
    private CohortColumnOption? _selectedColumn;

    [ObservableProperty]
    private CohortOperatorOption? _selectedOperator;

    [ObservableProperty]
    private string? _valueText;

    [ObservableProperty]
    private string? _value2Text;

    [ObservableProperty]
    private GroupVariableOption? _selectedGroupVariable;

    [ObservableProperty]
    private string _summaryText = "尚未加载数据";

    [ObservableProperty]
    private bool _isFiltered;

    [ObservableProperty]
    private bool _hasEmptyResult;

    public bool HasColumns => Columns.Count > 0;

    public bool HasConditions => Conditions.Count > 0;

    public bool ShowValueList => SelectedOperator?.ValueMode == CohortValueMode.ValueList;

    public bool ShowValueInput => SelectedOperator?.ValueMode is CohortValueMode.Single or CohortValueMode.Range;

    public bool ShowSecondInput => SelectedOperator?.ValueMode == CohortValueMode.Range;

    public string ValueWatermark => SelectedOperator?.ValueMode == CohortValueMode.Range ? "最小值" : "输入取值";

    public string Value2Watermark => "最大值";

    /// <summary>Filter summary joined with AND, used as the "已筛选：…" suffix in chart footers and exports.</summary>
    public string FilterDescription => string.Join(" 且 ", Conditions.Select(c => c.Label));

    public string HintText
    {
        get
        {
            if (SelectedColumn is null || SelectedOperator is null)
            {
                return string.Empty;
            }

            switch (SelectedOperator.ValueMode)
            {
                case CohortValueMode.ValueList:
                {
                    var selected = DistinctValues.Count(v => v.IsSelected);
                    if (DistinctValues.Count == 0)
                    {
                        return "该列没有可筛选的非空取值";
                    }

                    return selected == 0 ? "勾选要保留的取值（可多选）" : $"已选 {selected} 个取值";
                }
                case CohortValueMode.None:
                    return SelectedOperator.Operator == FilterOperator.IsMissing
                        ? "保留该列为空（缺失）的记录"
                        : "保留该列非空的记录";
                case CohortValueMode.Single:
                {
                    if (SelectedColumn.IsNumeric)
                    {
                        if (!string.IsNullOrWhiteSpace(ValueText) && !TryParseNumber(ValueText, out _))
                        {
                            return "请输入有效数字";
                        }

                        return WithRange("输入数值");
                    }

                    return "输入要匹配的文本（不区分大小写）";
                }
                case CohortValueMode.Range:
                {
                    var invalid = (!string.IsNullOrWhiteSpace(ValueText) && !TryParseNumber(ValueText, out _))
                                  || (!string.IsNullOrWhiteSpace(Value2Text) && !TryParseNumber(Value2Text, out _));
                    return invalid ? "请输入有效数字" : WithRange("输入数值范围（含边界）");
                }
                default:
                    return string.Empty;
            }
        }
    }

    public bool CanAddCondition
    {
        get
        {
            if (SelectedColumn is null || SelectedOperator is null)
            {
                return false;
            }

            switch (SelectedOperator.ValueMode)
            {
                case CohortValueMode.None:
                    return true;
                case CohortValueMode.ValueList:
                    return DistinctValues.Any(v => v.IsSelected);
                case CohortValueMode.Single:
                    if (string.IsNullOrWhiteSpace(ValueText))
                    {
                        return false;
                    }

                    return !SelectedColumn.IsNumeric || TryParseNumber(ValueText, out _);
                case CohortValueMode.Range:
                    return TryParseNumber(ValueText, out _) && TryParseNumber(Value2Text, out _);
                default:
                    return false;
            }
        }
    }

    /// <summary>Loads columns and grouping choices for a newly parsed dataset and resets any active filter.</summary>
    public void Load(XptTable primary, XptTable? waterfallTable, XptTable? responseTable, XptTable? subgroupTable)
    {
        ArgumentNullException.ThrowIfNull(primary);

        _suppress = true;
        try
        {
            _filter.Clear();
            Conditions.Clear();
            Columns.Clear();
            _filterSources.Clear();
            _filterSources.Add(primary);

            foreach (var option in CohortColumns.ListColumns(primary))
            {
                Columns.Add(option);
            }

            var others = new List<XptTable>();
            foreach (var table in new[] { subgroupTable, waterfallTable, responseTable })
            {
                if (table is null || ReferenceEquals(table, primary) || others.Any(t => ReferenceEquals(t, table)))
                {
                    continue;
                }

                others.Add(table);
                _filterSources.Add(table);
                foreach (var option in CohortColumns.ListColumns(table, table.Name))
                {
                    if (!Columns.Any(c => string.Equals(c.Name, option.Name, StringComparison.OrdinalIgnoreCase)))
                    {
                        Columns.Add(option);
                    }
                }
            }

            GroupVariables.Clear();
            GroupVariables.Add(new GroupVariableOption("自动识别（默认）", null));
            var seenGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var table in new[] { primary, waterfallTable })
            {
                if (table is null)
                {
                    continue;
                }

                foreach (var option in CohortColumns.ListGroupVariables(table))
                {
                    if (seenGroups.Add(option.Name))
                    {
                        GroupVariables.Add(new GroupVariableOption(option.DisplayLabel, option.Name));
                    }
                }
            }

            SelectedGroupVariable = GroupVariables[0];
            ValueText = string.Empty;
            Value2Text = string.Empty;
            IsFiltered = false;
            HasEmptyResult = false;
            SummaryText = $"全部 {CountSubjects(primary)} 例受试者 · {primary.RowCount} 行";
            NotifyConditionState();
            SelectedColumn = Columns.FirstOrDefault();
        }
        finally
        {
            _suppress = false;
        }

        if (SelectedColumn is not null)
        {
            BuildColumnOptions(SelectedColumn);
        }
    }

    /// <summary>Applies the current conditions to the given tables, updates the summary and returns the selection.</summary>
    public CohortSelection Apply(IReadOnlyList<XptTable?> tables)
    {
        var selection = _filter.Apply(tables);
        IsFiltered = selection.IsFiltered;
        HasEmptyResult = selection.IsFiltered && selection.MatchedSubjects == 0;
        SummaryText = selection.IsFiltered
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"命中 {selection.MatchedSubjects} / {selection.TotalSubjects} 例受试者 · {selection.MatchedRows} / {selection.TotalRows} 行")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"全部 {selection.TotalSubjects} 例受试者 · {selection.TotalRows} 行");
        return selection;
    }

    /// <summary>Removes one active condition and raises <see cref="CohortChanged"/>.</summary>
    public void RemoveCondition(CohortConditionItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!Conditions.Remove(item))
        {
            return;
        }

        _filter.Remove(item.Condition);
        NotifyConditionState();
        CohortChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void AddCondition()
    {
        if (!CanAddCondition || SelectedColumn is null || SelectedOperator is null)
        {
            return;
        }

        var condition = BuildCondition(SelectedColumn, SelectedOperator);
        _filter.Add(condition);
        Conditions.Add(new CohortConditionItem
        {
            Condition = condition,
            Label = Describe(condition, SelectedColumn),
        });
        NotifyConditionState();
        CohortChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ClearConditions()
    {
        if (Conditions.Count == 0 && !IsFiltered)
        {
            return;
        }

        _filter.Clear();
        Conditions.Clear();
        NotifyConditionState();
        CohortChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void SelectAllValues()
    {
        foreach (var item in DistinctValues)
        {
            item.IsSelected = true;
        }
    }

    [RelayCommand]
    private void ClearSelectedValues()
    {
        foreach (var item in DistinctValues)
        {
            item.IsSelected = false;
        }
    }

    partial void OnSelectedColumnChanged(CohortColumnOption? value)
    {
        if (_suppress)
        {
            return;
        }

        BuildColumnOptions(value);
    }

    partial void OnSelectedOperatorChanged(CohortOperatorOption? value)
    {
        if (_suppress)
        {
            return;
        }

        NotifyValueState();
    }

    partial void OnValueTextChanged(string? value)
    {
        OnPropertyChanged(nameof(CanAddCondition));
        OnPropertyChanged(nameof(HintText));
    }

    partial void OnValue2TextChanged(string? value)
    {
        OnPropertyChanged(nameof(CanAddCondition));
        OnPropertyChanged(nameof(HintText));
    }

    partial void OnSelectedGroupVariableChanged(GroupVariableOption? value)
    {
        if (_suppress)
        {
            return;
        }

        CohortChanged?.Invoke(this, EventArgs.Empty);
    }

    private void BuildColumnOptions(CohortColumnOption? column)
    {
        foreach (var item in DistinctValues)
        {
            item.PropertyChanged -= OnDistinctValuePropertyChanged;
        }

        Operators.Clear();
        DistinctValues.Clear();
        _columnRangeHint = string.Empty;

        if (column is null)
        {
            SelectedOperator = null;
            NotifyValueState();
            return;
        }

        var operators = column.IsNumeric ? NumericOperators : TextOperators;
        foreach (var option in operators)
        {
            Operators.Add(option);
        }

        var table = FindSource(column.Name);
        if (table is not null)
        {
            foreach (var value in CohortColumns.ListDistinctValues(table, column.Name))
            {
                var item = new CohortValueItem(value.Value, value.Count);
                item.PropertyChanged += OnDistinctValuePropertyChanged;
                DistinctValues.Add(item);
            }

            if (column.IsNumeric && CohortColumns.TryGetNumericRange(table, column.Name, out var min, out var max))
            {
                _columnRangeHint = string.Create(
                    CultureInfo.InvariantCulture,
                    $"数据范围 {min:0.##} – {max:0.##}");
            }
        }

        _suppress = true;
        try
        {
            SelectedOperator = Operators.FirstOrDefault();
            ValueText = string.Empty;
            Value2Text = string.Empty;
        }
        finally
        {
            _suppress = false;
        }

        NotifyValueState();
    }

    private void OnDistinctValuePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CohortValueItem.IsSelected))
        {
            OnPropertyChanged(nameof(CanAddCondition));
            OnPropertyChanged(nameof(HintText));
        }
    }

    private XptTable? FindSource(string variable)
    {
        foreach (var table in _filterSources)
        {
            if (table.FindColumn(variable) is not null)
            {
                return table;
            }
        }

        return null;
    }

    private CohortCondition BuildCondition(CohortColumnOption column, CohortOperatorOption option)
    {
        var mode = option.ValueMode;
        return mode switch
        {
            CohortValueMode.ValueList => new CohortCondition
            {
                Variable = column.Name,
                Operator = option.Operator,
                Values = DistinctValues.Where(v => v.IsSelected).Select(v => v.Value).ToList(),
            },
            CohortValueMode.Single => new CohortCondition
            {
                Variable = column.Name,
                Operator = option.Operator,
                Value = ValueText?.Trim(),
            },
            CohortValueMode.Range => new CohortCondition
            {
                Variable = column.Name,
                Operator = option.Operator,
                Value = ValueText?.Trim(),
                Value2 = Value2Text?.Trim(),
            },
            _ => new CohortCondition { Variable = column.Name, Operator = option.Operator },
        };
    }

    private static string Describe(CohortCondition condition, CohortColumnOption column)
    {
        var variable = column.Name;
        return condition.Operator switch
        {
            FilterOperator.Equals => $"{variable} = {condition.Value}",
            FilterOperator.NotEquals => $"{variable} ≠ {condition.Value}",
            FilterOperator.Contains => $"{variable} 包含 “{condition.Value}”",
            FilterOperator.NotContains => $"{variable} 不包含 “{condition.Value}”",
            FilterOperator.In => $"{variable} 属于 {FormatList(condition.Values)}",
            FilterOperator.NotIn => $"{variable} 不属于 {FormatList(condition.Values)}",
            FilterOperator.GreaterThan => $"{variable} > {condition.Value}",
            FilterOperator.GreaterOrEqual => $"{variable} ≥ {condition.Value}",
            FilterOperator.LessThan => $"{variable} < {condition.Value}",
            FilterOperator.LessOrEqual => $"{variable} ≤ {condition.Value}",
            FilterOperator.Between => $"{variable} 介于 {condition.Value} – {condition.Value2}",
            FilterOperator.IsMissing => $"{variable} 为空",
            FilterOperator.IsNotMissing => $"{variable} 非空",
            _ => variable,
        };
    }

    private static string FormatList(IReadOnlyList<string>? values)
    {
        if (values is null || values.Count == 0)
        {
            return "（空）";
        }

        return values.Count <= 3
            ? string.Join("、", values)
            : $"{string.Join("、", values.Take(3))} 等 {values.Count} 项";
    }

    private void NotifyConditionState()
    {
        OnPropertyChanged(nameof(HasConditions));
        OnPropertyChanged(nameof(FilterDescription));
        ClearConditionsCommand.NotifyCanExecuteChanged();
    }

    private void NotifyValueState()
    {
        OnPropertyChanged(nameof(ShowValueList));
        OnPropertyChanged(nameof(ShowValueInput));
        OnPropertyChanged(nameof(ShowSecondInput));
        OnPropertyChanged(nameof(ValueWatermark));
        OnPropertyChanged(nameof(Value2Watermark));
        OnPropertyChanged(nameof(HintText));
        OnPropertyChanged(nameof(CanAddCondition));
    }

    private string WithRange(string prefix)
        => string.IsNullOrEmpty(_columnRangeHint) ? prefix : $"{prefix}，{_columnRangeHint}";

    private static bool TryParseNumber(string? text, out double value)
    {
        value = 0d;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        const NumberStyles styles = NumberStyles.Float | NumberStyles.AllowThousands;
        return double.TryParse(text.Trim(), styles, CultureInfo.InvariantCulture, out value)
               || double.TryParse(text.Trim(), styles, CultureInfo.CurrentCulture, out value);
    }

    private static int CountSubjects(XptTable table)
    {
        var uid = table.FindColumn("USUBJID");
        if (uid is not { IsCharacter: true })
        {
            return table.RowCount;
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var row = 0; row < table.RowCount; row++)
        {
            var id = uid.GetString(row)?.Trim();
            if (!string.IsNullOrEmpty(id))
            {
                ids.Add(id);
            }
        }

        return ids.Count;
    }
}
