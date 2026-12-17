using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using Avalonia.Styling;
using Avalonia.VisualTree;
using StatFigure.Core.Charts.PoolPlot;

namespace StatFigure.Charts;

/// <summary>
/// Swimmer (pool) plot: one horizontal lane per subject, ordered by time-to-event duration. Bars are coloured by
/// treatment group; censored subjects are drawn lighter with an arrow at the end of the bar. Hovering a lane shows a
/// detail card. The control is fully custom-drawn and takes every colour from styled properties.
/// </summary>
public sealed partial class PoolChart : Control, ICustomHitTest
{
    /// <summary>The pool plot data to draw; <see langword="null"/> or empty shows <see cref="EmptyLabel"/>.</summary>
    public static readonly StyledProperty<PoolPlotData?> DataProperty =
        AvaloniaProperty.Register<PoolChart, PoolPlotData?>(nameof(Data));

    /// <summary>Shows the duration value at the end of each bar (default true).</summary>
    public static readonly StyledProperty<bool> ShowValuesProperty =
        AvaloniaProperty.Register<PoolChart, bool>(nameof(ShowValues), true);

    /// <summary>Shows the legend row above the plot: treatment groups and the event / censored key (default true).</summary>
    public static readonly StyledProperty<bool> IsLegendVisibleProperty =
        AvaloniaProperty.Register<PoolChart, bool>(nameof(IsLegendVisible), true);

    /// <summary>Message shown when there is no data.</summary>
    public static readonly StyledProperty<string> EmptyLabelProperty =
        AvaloniaProperty.Register<PoolChart, string>(nameof(EmptyLabel), "暂无可展示的数据");

    /// <summary>Categorical palette for treatment groups; <see langword="null"/> uses <see cref="PoolChartDefaults.SeriesColors"/>.</summary>
    public static readonly StyledProperty<IReadOnlyList<Color>?> PaletteProperty =
        AvaloniaProperty.Register<PoolChart, IReadOnlyList<Color>?>(nameof(Palette));

    /// <summary>Primary text brush (subject ids, hovered values, tooltip).</summary>
    public static readonly StyledProperty<IBrush> TextBrushProperty =
        AvaloniaProperty.Register<PoolChart, IBrush>(nameof(TextBrush), PoolChartDefaults.Text);

    /// <summary>Secondary text brush (axis ticks, legend captions, idle value labels).</summary>
    public static readonly StyledProperty<IBrush> SecondaryTextBrushProperty =
        AvaloniaProperty.Register<PoolChart, IBrush>(nameof(SecondaryTextBrush), PoolChartDefaults.SecondaryText);

    /// <summary>Vertical grid line brush.</summary>
    public static readonly StyledProperty<IBrush> GridBrushProperty =
        AvaloniaProperty.Register<PoolChart, IBrush>(nameof(GridBrush), PoolChartDefaults.Grid);

    /// <summary>Axis baseline and tick mark brush.</summary>
    public static readonly StyledProperty<IBrush> AxisBrushProperty =
        AvaloniaProperty.Register<PoolChart, IBrush>(nameof(AxisBrush), PoolChartDefaults.Axis);

    /// <summary>Horizontal lane separator brush.</summary>
    public static readonly StyledProperty<IBrush> LaneBrushProperty =
        AvaloniaProperty.Register<PoolChart, IBrush>(nameof(LaneBrush), PoolChartDefaults.Lane);

    /// <summary>Background of the hovered lane.</summary>
    public static readonly StyledProperty<IBrush> HoverBandBrushProperty =
        AvaloniaProperty.Register<PoolChart, IBrush>(nameof(HoverBandBrush), PoolChartDefaults.HoverBand);

    /// <summary>Tooltip card background.</summary>
    public static readonly StyledProperty<IBrush> TooltipBackgroundBrushProperty =
        AvaloniaProperty.Register<PoolChart, IBrush>(nameof(TooltipBackgroundBrush), PoolChartDefaults.TooltipBackground);

    /// <summary>Tooltip card border.</summary>
    public static readonly StyledProperty<IBrush> TooltipBorderBrushProperty =
        AvaloniaProperty.Register<PoolChart, IBrush>(nameof(TooltipBorderBrush), PoolChartDefaults.TooltipBorder);

    private static readonly StyledProperty<double> RevealProgressProperty =
        AvaloniaProperty.Register<PoolChart, double>("RevealProgress", 1d);

    private readonly TooltipLayer _tooltip;

    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);

    private CancellationTokenSource? _revealCts;

    /// <summary>Creates an empty pool chart.</summary>
    public PoolChart()
    {
        _tooltip = new TooltipLayer(this);
        VisualChildren.Add(_tooltip);
        LogicalChildren.Add(_tooltip);
        ClipToBounds = true;
        Focusable = false;
    }

    static PoolChart()
    {
        AffectsRender<PoolChart>(
            DataProperty,
            ShowValuesProperty,
            IsLegendVisibleProperty,
            EmptyLabelProperty,
            PaletteProperty,
            TextBrushProperty,
            SecondaryTextBrushProperty,
            GridBrushProperty,
            AxisBrushProperty,
            LaneBrushProperty,
            HoverBandBrushProperty,
            TooltipBackgroundBrushProperty,
            TooltipBorderBrushProperty,
            RevealProgressProperty);
    }

    /// <inheritdoc cref="DataProperty"/>
    public PoolPlotData? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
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

    /// <inheritdoc cref="LaneBrushProperty"/>
    public IBrush LaneBrush
    {
        get => GetValue(LaneBrushProperty);
        set => SetValue(LaneBrushProperty, value);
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

    /// <summary>The whole box takes the pointer, not only the painted bars.</summary>
    bool ICustomHitTest.HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 640d : availableSize.Width;
        var height = double.IsInfinity(availableSize.Height) ? 360d : availableSize.Height;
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
        else if (change.Property == IsLegendVisibleProperty)
        {
            InvalidateMeasure();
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
        var index = HitRow(point);
        var marker = HitMarker(point, index);
        var markerSubject = marker is null ? -1 : index;
        var changed = index != _hoverIndex
            || !ReferenceEquals(marker, _hoverMarker)
            || markerSubject != _hoverMarkerSubject;
        _pointer = point;
        _pointerInside = true;

        if (changed)
        {
            _hoverIndex = index;
            _hoverMarker = marker;
            _hoverMarkerSubject = markerSubject;
            Cursor = marker is null ? Cursor.Default : HandCursor;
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
        var changed = _hoverIndex != -1 || _hoverMarker is not null;
        _hoverIndex = -1;
        _hoverMarker = null;
        _hoverMarkerSubject = -1;
        if (changed)
        {
            Cursor = Cursor.Default;
            InvalidateVisual();
        }

        _tooltip.InvalidateVisual();
    }

    /// <summary>Marker under a point in control coordinates, or <see langword="null"/>.</summary>
    private PoolPlotMarker? HitMarker(Point point, int rowIndex)
    {
        if (rowIndex < 0 || _markerHits.Count == 0)
        {
            return null;
        }

        PoolPlotMarker? best = null;
        var bestDistance = double.MaxValue;
        foreach (var hit in _markerHits)
        {
            if (hit.SubjectIndex != rowIndex)
            {
                continue;
            }

            var dx = point.X - hit.X;
            var dy = point.Y - hit.Y;
            var distance = dx * dx + dy * dy;
            var reach = hit.Radius + 4d;
            if (distance <= reach * reach && distance < bestDistance)
            {
                bestDistance = distance;
                best = hit.Marker;
            }
        }

        return best;
    }

    /// <summary>Row index under a point in control coordinates, or -1.</summary>
    private int HitRow(Point point)
    {
        var data = Data;
        if (data is null || data.Subjects.Count == 0 || _rowHeight <= 0d)
        {
            return -1;
        }

        if (point.X < 0d || point.X > Bounds.Width || point.Y < _contentTop || point.Y >= _contentTop + _rowHeight * data.Subjects.Count)
        {
            return -1;
        }

        var index = (int)((point.Y - _contentTop) / _rowHeight);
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
        private readonly PoolChart _owner;

        public TooltipLayer(PoolChart owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context) => _owner.RenderTooltip(context);
    }
}
