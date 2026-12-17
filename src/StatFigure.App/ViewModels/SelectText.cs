using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Xpt;

namespace StatFigure.App.ViewModels;

/// <summary>Plain-text labels for Arc Select fields, which draw one uniform text line per option.</summary>
public static class SelectText
{
    public static readonly Func<object?, string?> Parameter = item => item switch
    {
        PoolParameterOption p => $"{p.Code}  {p.Name}  {p.Count} 例",
        _ => item?.ToString(),
    };

    public static readonly Func<object?, string?> Sort = item => item switch
    {
        SortOption s => $"{s.Label}  {s.Hint}",
        _ => item?.ToString(),
    };

    public static readonly Func<object?, string?> Group = item => item switch
    {
        SpiderGroupOption g => g.Label,
        _ => item?.ToString(),
    };

    public static readonly Func<object?, string?> CohortColumn = item => item switch
    {
        CohortColumnOption c => c.DisplayLabel,
        _ => item?.ToString(),
    };

    public static readonly Func<object?, string?> CohortOperator = item => item switch
    {
        CohortOperatorOption o => o.Label,
        _ => item?.ToString(),
    };

    public static readonly Func<object?, string?> GroupVariable = item => item switch
    {
        GroupVariableOption g => g.Label,
        _ => item?.ToString(),
    };
}
