using Avalonia.Media;
using Avalonia.Media.Immutable;
using StatFigure.Core.Charts.PoolPlot;

namespace StatFigure.Charts;

/// <summary>
/// Shared visual defaults for the chart controls. New chart types should take their series colours from here so the
/// whole workbench stays consistent.
/// </summary>
public static class PoolChartDefaults
{
    /// <summary>Categorical series colours, assigned to groups in legend order.</summary>
    public static readonly IReadOnlyList<Color> SeriesColors =
    [
        Color.Parse("#2563EB"),
        Color.Parse("#0D9488"),
        Color.Parse("#F59E0B"),
        Color.Parse("#7C3AED"),
        Color.Parse("#EC4899"),
        Color.Parse("#64748B"),
        Color.Parse("#0EA5E9"),
        Color.Parse("#84CC16"),
    ];

    public static readonly IBrush Text = new ImmutableSolidColorBrush(Color.Parse("#0F172A"));
    public static readonly IBrush SecondaryText = new ImmutableSolidColorBrush(Color.Parse("#64748B"));
    public static readonly IBrush Grid = new ImmutableSolidColorBrush(Color.Parse("#E9EEF6"));
    public static readonly IBrush Axis = new ImmutableSolidColorBrush(Color.Parse("#CBD5E1"));
    public static readonly IBrush Lane = new ImmutableSolidColorBrush(Color.Parse("#F1F5F9"));
    public static readonly IBrush HoverBand = new ImmutableSolidColorBrush(Color.Parse("#EAF2FF"));
    public static readonly IBrush TooltipBackground = new ImmutableSolidColorBrush(Color.Parse("#FFFFFF"));
    public static readonly IBrush TooltipBorder = new ImmutableSolidColorBrush(Color.Parse("#E2E8F0"));
    public static readonly IBrush EventBadgeBackground = new ImmutableSolidColorBrush(Color.Parse("#FEECEF"));
    public static readonly IBrush EventBadgeForeground = new ImmutableSolidColorBrush(Color.Parse("#BE123C"));
    public static readonly IBrush CensoredBadgeBackground = new ImmutableSolidColorBrush(Color.Parse("#EEF2F7"));
    public static readonly IBrush CensoredBadgeForeground = new ImmutableSolidColorBrush(Color.Parse("#475569"));

    /// <summary>Colour of the solid "event" swatch in the legend status key.</summary>
    public static readonly Color EventKeyColor = Color.Parse("#475569");

    /// <summary>Colour of the light, arrow-tipped "censored" swatch in the legend status key.</summary>
    public static readonly Color CensoredKeyColor = Color.Parse("#64748B");

    /// <summary>Marker colour of complete response (CR).</summary>
    public static readonly Color MarkerCompleteResponse = Color.Parse("#047857");

    /// <summary>Marker colour of partial response (PR).</summary>
    public static readonly Color MarkerPartialResponse = Color.Parse("#059669");

    /// <summary>Marker colour of stable disease (SD).</summary>
    public static readonly Color MarkerStableDisease = Color.Parse("#64748B");

    /// <summary>Marker colour of progressive disease (PD).</summary>
    public static readonly Color MarkerProgressiveDisease = Color.Parse("#DC2626");

    /// <summary>Marker colour of not evaluable / unknown responses.</summary>
    public static readonly Color MarkerNotEvaluable = Color.Parse("#94A3B8");

    /// <summary>Colour of a response marker category.</summary>
    public static Color ResponseColor(ResponseCategory category) => category switch
    {
        ResponseCategory.CompleteResponse => MarkerCompleteResponse,
        ResponseCategory.PartialResponse => MarkerPartialResponse,
        ResponseCategory.StableDisease => MarkerStableDisease,
        ResponseCategory.ProgressiveDisease => MarkerProgressiveDisease,
        _ => MarkerNotEvaluable,
    };

    /// <summary>Short code shown in the legend and marker tooltip for a response category.</summary>
    public static string ResponseCode(ResponseCategory category) => ResponseCategories.Code(category);

    /// <summary>Resolves a palette slot, wrapping around when there are more groups than colours.</summary>
    public static Color SeriesColor(IReadOnlyList<Color>? palette, int index)
    {
        var source = palette is { Count: > 0 } ? palette : SeriesColors;
        var normalized = ((index % source.Count) + source.Count) % source.Count;
        return source[normalized];
    }

    /// <summary>Returns the same colour with a different alpha.</summary>
    public static Color WithAlpha(Color color, double alpha)
        => Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0d, 1d) * 255d), color.R, color.G, color.B);
}
