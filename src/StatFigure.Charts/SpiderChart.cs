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
using StatFigure.Core.Charts.Spider;

namespace StatFigure.Charts;

/// <summary>
/// Spider plot: one polyline per subject connecting the baseline (0% at day 0) and every post-baseline tumour
/// assessment over study day, coloured by best overall response with optional RECIST threshold reference lines.
/// Hovering a trajectory or node highlights the subject and shows a detail card. Fully custom-drawn; every colour
/// comes from styled properties.
/// </summary>
public sealed partial class SpiderChart : Control, ICustomHitTest
{
    /// <summary>The spider data to draw; <see langword="null"/> or empty shows <see cref="EmptyLabel"/>.</summary>
    public static readonly StyledProperty<SpiderPlotData?> DataProperty =
        AvaloniaProperty.Register<SpiderChart, SpiderPlotData?>(nameof(Data));

    /// <summary>Draws the dashed RECIST -30% / +20% reference lines and their legend key (default true).</summary>
    public static readonly StyledProperty<bool> ShowThresholdsProperty =
        AvaloniaProperty.Register<SpiderChart, bool>(nameof(ShowThresholds), true);

    /// <summary>Shows the legend row above the plot: response categories and the threshold key (default true).</summary>
    public static readonly StyledProperty<bool> IsLegendVisibleProperty =
        AvaloniaProperty.Register<SpiderChart, bool>(nameof(IsLegendVisible), true);

    /// <summary>Message shown when there is no data.</summary>
    public static readonly StyledProperty<string> EmptyLabelProperty =
        AvaloniaProperty.Register<SpiderChart, string>(nameof(EmptyLabel), "暂无可展示的数据");

    /// <summary>Categorical palette for treatment groups (tooltip dot); <see langword="null"/> uses <see cref="PoolChartDefaults.SeriesColors"/>.</summary>
    public static readonly StyledProperty<IReadOnlyList<Color>?> PaletteProperty =
        AvaloniaProperty.Register<SpiderChart, IReadOnlyList<Color>?>(nameof(Palette));

    /// <summary>Primary text brush (axis values, tooltip).</summary>
    public static readonly StyledProperty<IBrush> TextBrushProperty =
        AvaloniaProperty.Register<SpiderChart, IBrush>(nameof(TextBrush), PoolChartDefaults.Text);

    /// <summary>Secondary text brush (axis ticks, legend captions, titles).</summary>
    public static readonly StyledProperty<IBrush> SecondaryTextBrushProperty =
        AvaloniaProperty.Register<SpiderChart, IBrush>(nameof(SecondaryTextBrush), PoolChartDefaults.SecondaryText);

    /// <summary>Grid line brush.</summary>
    public static readonly StyledProperty<IBrush> GridBrushProperty =
        AvaloniaProperty.Register<SpiderChart, IBrush>(nameof(GridBrush), PoolChartDefaults.Grid);

    /// <summary>Axis baseline and tick mark brush.</summary>
    public static readonly StyledProperty<IBrush> AxisBrushProperty =
        AvaloniaProperty.Register<SpiderChart, IBrush>(nameof(AxisBrush), PoolChartDefaults.Axis);

    /// <summary>Tooltip card background.</summary>
    public static readonly StyledProperty<IBrush> TooltipBackgroundBrushProperty =
        AvaloniaProperty.Register<SpiderChart, IBrush>(nameof(TooltipBackgroundBrush), PoolChartDefaults.TooltipBackground);

    /// <summary>Tooltip card border.</summary>
    public static readonly StyledProperty<IBrush> TooltipBorderBrushProperty =
        AvaloniaProperty.Register<SpiderChart, IBrush>(nameof(TooltipBorderBrush), PoolChartDefaults.TooltipBorder);

    private static readonly StyledProperty<double> RevealProgressProperty =
        AvaloniaProperty.Register<SpiderChart, double>("RevealProgress", 1d);

    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);

    private readonly TooltipLayer _tooltip;

    private CancellationTokenSource? _revealCts;

    /// <summary>Creates an empty spider chart.</summary>
    public SpiderChart()
    {
        _tooltip = new TooltipLayer(this);
        VisualChildren.Add(_tooltip);
        LogicalChildren.Add(_tooltip);
        ClipToBounds = true;
        Focusable = false;
    }

    static SpiderChart()
    {
        AffectsRender<SpiderChart>(
            DataProperty,
            ShowThresholdsProperty,
            IsLegendVisibleProperty,
            EmptyLabelProperty,
            PaletteProperty,
            TextBrushProperty,
            SecondaryTextBrushProperty,
            GridBrushProperty,
            AxisBrushProperty,
            TooltipBackgroundBrushProperty,
            TooltipBorderBrushProperty,
            RevealProgressProperty);
    }

    /// <inheritdoc cref="DataProperty"/>
    public SpiderPlotData? Data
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

    /// <summary>The whole box takes the pointer so nearby trajectories and nodes can show their hover card.</summary>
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
        var hit = HitTestPoint(point);
        var inside = hit.Subject >= 0;
        var changed = hit.Subject != _hoverSubject || hit.Point != _hoverPoint || inside != _pointerInside;
        _pointerInside = inside;

        if (changed)
        {
            _hoverSubject = hit.Subject;
            _hoverPoint = hit.Point;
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
        var changed = _hoverSubject != -1 || _hoverPoint != -1;
        _hoverSubject = -1;
        _hoverPoint = -1;
        if (changed)
        {
            Cursor = Cursor.Default;
            InvalidateVisual();
        }

        _tooltip.InvalidateVisual();
    }

    /// <summary>Finds the nearest node (within 11 px) or otherwise the nearest trajectory segment (within 7 px).</summary>
    private (int Subject, int Point) HitTestPoint(Point point)
    {
        var data = Data;
        if (data is null || data.Subjects.Count == 0
            || _plotRight - _plotLeft <= 0d
            || _xMax - _xMin <= 1e-9d
            || _yMax - _yMin <= 1e-9d)
        {
            return (-1, -1);
        }

        if (point.X < _plotLeft - 14d || point.X > _plotRight + 14d
            || point.Y < _plotTop - 14d || point.Y > _plotBottom + 14d)
        {
            return (-1, -1);
        }

        var nearestSubject = -1;
        var nearestPoint = -1;
        var nearestDistanceSq = 11d * 11d;
        for (var s = 0; s < data.Subjects.Count; s++)
        {
            var points = data.Subjects[s].Points;
            for (var p = 0; p < points.Count; p++)
            {
                var dx = X(points[p].TimeDays) - point.X;
                var dy = Y(points[p].PercentChange) - point.Y;
                var distanceSq = dx * dx + dy * dy;
                if (distanceSq < nearestDistanceSq)
                {
                    nearestDistanceSq = distanceSq;
                    nearestSubject = s;
                    nearestPoint = p;
                }
            }
        }

        if (nearestSubject >= 0)
        {
            return (nearestSubject, nearestPoint);
        }

        var bestSegmentSubject = -1;
        var bestSegmentPoint = -1;
        var bestSegmentDistanceSq = 7d * 7d;
        for (var s = 0; s < data.Subjects.Count; s++)
        {
            var points = data.Subjects[s].Points;
            for (var i = 1; i < points.Count; i++)
            {
                var start = new Point(X(points[i - 1].TimeDays), Y(points[i - 1].PercentChange));
                var end = new Point(X(points[i].TimeDays), Y(points[i].PercentChange));
                var (distanceSq, t) = DistanceToSegmentSquared(point, start, end);
                if (distanceSq < bestSegmentDistanceSq)
                {
                    bestSegmentDistanceSq = distanceSq;
                    bestSegmentSubject = s;
                    bestSegmentPoint = t <= 0.5d ? i - 1 : i;
                }
            }
        }

        return (bestSegmentSubject, bestSegmentPoint);
    }

    private static (double DistanceSq, double T) DistanceToSegmentSquared(Point point, Point start, Point end)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var lengthSq = dx * dx + dy * dy;
        if (lengthSq <= 1e-9d)
        {
            var ex = point.X - start.X;
            var ey = point.Y - start.Y;
            return (ex * ex + ey * ey, 0d);
        }

        var t = Math.Clamp(((point.X - start.X) * dx + (point.Y - start.Y) * dy) / lengthSq, 0d, 1d);
        var px = start.X + t * dx - point.X;
        var py = start.Y + t * dy - point.Y;
        return (px * px + py * py, t);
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
        private readonly SpiderChart _owner;

        public TooltipLayer(SpiderChart owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context) => _owner.RenderTooltip(context);
    }
}
