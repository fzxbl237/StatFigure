using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using Avalonia.Styling;
using Avalonia.VisualTree;
using StatFigure.Core.Charts.Waterfall;

namespace StatFigure.Charts;

/// <summary>
/// Waterfall plot: one vertical bar per subject sorted by best percent change from baseline, coloured by best overall
/// response with optional RECIST threshold reference lines. Hovering a bar shows a detail card. The control is fully
/// custom-drawn and takes every colour from styled properties.
/// </summary>
public sealed partial class WaterfallChart : Control, ICustomHitTest
{
    /// <summary>The waterfall data to draw; <see langword="null"/> or empty shows <see cref="EmptyLabel"/>.</summary>
    public static readonly StyledProperty<WaterfallPlotData?> DataProperty =
        AvaloniaProperty.Register<WaterfallChart, WaterfallPlotData?>(nameof(Data));

    /// <summary>Draws the dashed RECIST -30% / +20% reference lines and their legend key (default true).</summary>
    public static readonly StyledProperty<bool> ShowThresholdsProperty =
        AvaloniaProperty.Register<WaterfallChart, bool>(nameof(ShowThresholds), true);

    /// <summary>Shows the signed percent value above or below each bar when the bars are wide enough (default true).</summary>
    public static readonly StyledProperty<bool> ShowValuesProperty =
        AvaloniaProperty.Register<WaterfallChart, bool>(nameof(ShowValues), true);

    /// <summary>Shows the legend row above the plot: response categories and the threshold key (default true).</summary>
    public static readonly StyledProperty<bool> IsLegendVisibleProperty =
        AvaloniaProperty.Register<WaterfallChart, bool>(nameof(IsLegendVisible), true);

    /// <summary>Message shown when there is no data.</summary>
    public static readonly StyledProperty<string> EmptyLabelProperty =
        AvaloniaProperty.Register<WaterfallChart, string>(nameof(EmptyLabel), "暂无可展示的数据");

    /// <summary>Categorical palette for treatment groups; <see langword="null"/> uses <see cref="PoolChartDefaults.SeriesColors"/>.</summary>
    public static readonly StyledProperty<IReadOnlyList<Color>?> PaletteProperty =
        AvaloniaProperty.Register<WaterfallChart, IReadOnlyList<Color>?>(nameof(Palette));

    /// <summary>Primary text brush (axis values, hovered values, tooltip).</summary>
    public static readonly StyledProperty<IBrush> TextBrushProperty =
        AvaloniaProperty.Register<WaterfallChart, IBrush>(nameof(TextBrush), PoolChartDefaults.Text);

    /// <summary>Secondary text brush (axis ticks, legend captions, idle value labels).</summary>
    public static readonly StyledProperty<IBrush> SecondaryTextBrushProperty =
        AvaloniaProperty.Register<WaterfallChart, IBrush>(nameof(SecondaryTextBrush), PoolChartDefaults.SecondaryText);

    /// <summary>Horizontal grid line brush.</summary>
    public static readonly StyledProperty<IBrush> GridBrushProperty =
        AvaloniaProperty.Register<WaterfallChart, IBrush>(nameof(GridBrush), PoolChartDefaults.Grid);

    /// <summary>Axis baseline and tick mark brush.</summary>
    public static readonly StyledProperty<IBrush> AxisBrushProperty =
        AvaloniaProperty.Register<WaterfallChart, IBrush>(nameof(AxisBrush), PoolChartDefaults.Axis);

    /// <summary>Background of the hovered bar column.</summary>
    public static readonly StyledProperty<IBrush> HoverBandBrushProperty =
        AvaloniaProperty.Register<WaterfallChart, IBrush>(nameof(HoverBandBrush), PoolChartDefaults.HoverBand);

    /// <summary>Tooltip card background.</summary>
    public static readonly StyledProperty<IBrush> TooltipBackgroundBrushProperty =
        AvaloniaProperty.Register<WaterfallChart, IBrush>(nameof(TooltipBackgroundBrush), PoolChartDefaults.TooltipBackground);

    /// <summary>Tooltip card border.</summary>
    public static readonly StyledProperty<IBrush> TooltipBorderBrushProperty =
        AvaloniaProperty.Register<WaterfallChart, IBrush>(nameof(TooltipBorderBrush), PoolChartDefaults.TooltipBorder);

    private static readonly StyledProperty<double> RevealProgressProperty =
        AvaloniaProperty.Register<WaterfallChart, double>("RevealProgress", 1d);

    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);

    private readonly TooltipLayer _tooltip;

    private CancellationTokenSource? _revealCts;

    /// <summary>Creates an empty waterfall chart.</summary>
    public WaterfallChart()
    {
        _tooltip = new TooltipLayer(this);
        VisualChildren.Add(_tooltip);
        LogicalChildren.Add(_tooltip);
        ClipToBounds = true;
        Focusable = false;
    }

    static WaterfallChart()
    {
        AffectsRender<WaterfallChart>(
            DataProperty,
            ShowThresholdsProperty,
            ShowValuesProperty,
            IsLegendVisibleProperty,
            EmptyLabelProperty,
            PaletteProperty,
            TextBrushProperty,
            SecondaryTextBrushProperty,
            GridBrushProperty,
            AxisBrushProperty,
            HoverBandBrushProperty,
            TooltipBackgroundBrushProperty,
            TooltipBorderBrushProperty,
            RevealProgressProperty);
    }

    /// <inheritdoc cref="DataProperty"/>
    public WaterfallPlotData? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <inheritdoc cref="ShowThresholdsProperty"/>
    public bool ShowThresholds
    {
        get => GetValue(ShowThresholdsProperty);
        set => SetValue(ShowThresholdsProperty, value);
    }

    /// <inheritdoc cref="ShowValuesProperty"/>
    public bool ShowValues
    {
        get => GetValue(ShowValuesProperty);
        set => SetValue(ShowValuesProperty, value);
    }

    /// <inheritdoc cref="IsLegendVisibleProperty"/>
    public bool IsLegendVisible
    {
        get => GetValue(IsLegendVisibleProperty);
        set => SetValue(IsLegendVisibleProperty, value);
    }

    /// <inheritdoc cref="EmptyLabelProperty"/>
    public string EmptyLabel
    {
        get => GetValue(EmptyLabelProperty);
        set => SetValue(EmptyLabelProperty, value);
    }

    /// <inheritdoc cref="PaletteProperty"/>
    public IReadOnlyList<Color>? Palette
    {
        get => GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value);
    }

    /// <inheritdoc cref="TextBrushProperty"/>
    public IBrush TextBrush
    {
        get => GetValue(TextBrushProperty);
        set => SetValue(TextBrushProperty, value);
    }

    /// <inheritdoc cref="SecondaryTextBrushProperty"/>
    public IBrush SecondaryTextBrush
    {
        get => GetValue(SecondaryTextBrushProperty);
        set => SetValue(SecondaryTextBrushProperty, value);
    }

    /// <inheritdoc cref="GridBrushProperty"/>
    public IBrush GridBrush
    {
        get => GetValue(GridBrushProperty);
        set => SetValue(GridBrushProperty, value);
    }

    /// <inheritdoc cref="AxisBrushProperty"/>
    public IBrush AxisBrush
    {
        get => GetValue(AxisBrushProperty);
        set => SetValue(AxisBrushProperty, value);
    }

    /// <inheritdoc cref="HoverBandBrushProperty"/>
    public IBrush HoverBandBrush
    {
        get => GetValue(HoverBandBrushProperty);
        set => SetValue(HoverBandBrushProperty, value);
    }

    /// <inheritdoc cref="TooltipBackgroundBrushProperty"/>
    public IBrush TooltipBackgroundBrush
    {
        get => GetValue(TooltipBackgroundBrushProperty);
        set => SetValue(TooltipBackgroundBrushProperty, value);
    }

    /// <inheritdoc cref="TooltipBorderBrushProperty"/>
    public IBrush TooltipBorderBrush
    {
        get => GetValue(TooltipBorderBrushProperty);
        set => SetValue(TooltipBorderBrushProperty, value);
    }

    /// <summary>The whole box takes the pointer so each bar column can show its hover card.</summary>
    bool ICustomHitTest.HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 760d : availableSize.Width;
        var height = double.IsInfinity(availableSize.Height) ? 440d : availableSize.Height;
        _tooltip.Measure(availableSize);
        return new Size(Math.Max(0d, width), Math.Max(0d, height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _tooltip.Arrange(new Rect(finalSize));
        return finalSize;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == DataProperty)
        {
            ClearHover();
            StartReveal();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Data is { Subjects.Count: > 0 } && GetValue(RevealProgressProperty) < 1d)
        {
            StartReveal();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _revealCts?.Cancel();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        var index = HitColumn(point);
        var inside = index >= 0;
        var changed = index != _hoverIndex || inside != _pointerInside;
        _pointer = point;
        _pointerInside = inside;

        if (changed)
        {
            _hoverIndex = index;
            Cursor = inside ? s_handCursor : Cursor.Default;
            InvalidateVisual();
        }

        _tooltip.InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ClearHover();
    }

    private void ClearHover()
    {
        _pointerInside = false;
        var changed = _hoverIndex != -1;
        _hoverIndex = -1;
        if (changed)
        {
            Cursor = Cursor.Default;
            InvalidateVisual();
        }

        _tooltip.InvalidateVisual();
    }

    /// <summary>Bar column index under a point in control coordinates, or -1.</summary>
    private int HitColumn(Point point)
    {
        var data = Data;
        if (data is null || data.Subjects.Count == 0 || _slotWidth <= 0d)
        {
            return -1;
        }

        if (point.X < _plotLeft || point.X >= _plotRight || point.Y < _plotTop - 6d || point.Y > _plotBottom + 26d)
        {
            return -1;
        }

        var index = (int)((point.X - _plotLeft) / _slotWidth);
        return index >= 0 && index < data.Subjects.Count ? index : -1;
    }

    private void StartReveal()
    {
        _revealCts?.Cancel();
        _revealCts?.Dispose();
        _revealCts = null;

        var data = Data;
        if (data is null || data.Subjects.Count == 0 || !this.IsAttachedToVisualTree() || TopLevel.GetTopLevel(this) is null)
        {
            SetCurrentValue(RevealProgressProperty, 1d);
            return;
        }

        var cts = new CancellationTokenSource();
        _revealCts = cts;
        SetCurrentValue(RevealProgressProperty, 0d);

        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(680),
            Easing = new CubicEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters = { new Setter(RevealProgressProperty, 0d) },
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters = { new Setter(RevealProgressProperty, 1d) },
                },
            },
        };

        _ = RunRevealAsync(animation, cts);
    }

    private async Task RunRevealAsync(Animation animation, CancellationTokenSource cts)
    {
        try
        {
            // Avalonia 12 keeps the cancellation-aware overload internal; starting a new keyframe animation on the
            // same property replaces the previous one, and the identity check below guards the final state.
            await animation.RunAsync(this);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer data set.
        }
        catch
        {
            // The reveal is decorative; never let it break rendering.
        }
        finally
        {
            if (ReferenceEquals(_revealCts, cts))
            {
                SetCurrentValue(RevealProgressProperty, 1d);
            }
        }
    }

    private sealed class TooltipLayer : Control
    {
        private readonly WaterfallChart _owner;

        public TooltipLayer(WaterfallChart owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context) => _owner.RenderTooltip(context);
    }
}
