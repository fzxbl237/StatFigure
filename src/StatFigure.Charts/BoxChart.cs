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
using StatFigure.Core.Charts.Box;

namespace StatFigure.Charts;

/// <summary>
/// Box plot: one vertical box-and-whisker per treatment group (1.5 × IQR whiskers, median line, mean marker) with
/// deterministically jittered individual observations and hollow outlier markers. Hovering a group highlights its
/// column and shows a detail card. Fully custom-drawn; every colour comes from styled properties.
/// </summary>
public sealed partial class BoxChart : Control, ICustomHitTest
{
    /// <summary>The box plot data to draw; <see langword="null"/> or empty shows <see cref="EmptyLabel"/>.</summary>
    public static readonly StyledProperty<BoxPlotData?> DataProperty =
        AvaloniaProperty.Register<BoxChart, BoxPlotData?>(nameof(Data));

    /// <summary>Overlays every observation as a jittered point (default true); outliers are always drawn.</summary>
    public static readonly StyledProperty<bool> ShowPointsProperty =
        AvaloniaProperty.Register<BoxChart, bool>(nameof(ShowPoints), true);

    /// <summary>Draws the per-group mean as a small white circle (default true).</summary>
    public static readonly StyledProperty<bool> ShowMeanProperty =
        AvaloniaProperty.Register<BoxChart, bool>(nameof(ShowMean), true);

    /// <summary>Message shown when there is no data.</summary>
    public static readonly StyledProperty<string> EmptyLabelProperty =
        AvaloniaProperty.Register<BoxChart, string>(nameof(EmptyLabel), "暂无可展示的数据");

    /// <summary>Categorical palette for treatment groups; <see langword="null"/> uses <see cref="PoolChartDefaults.SeriesColors"/>.</summary>
    public static readonly StyledProperty<IReadOnlyList<Color>?> PaletteProperty =
        AvaloniaProperty.Register<BoxChart, IReadOnlyList<Color>?>(nameof(Palette));

    /// <summary>Primary text brush (labels, tooltip).</summary>
    public static readonly StyledProperty<IBrush> TextBrushProperty =
        AvaloniaProperty.Register<BoxChart, IBrush>(nameof(TextBrush), PoolChartDefaults.Text);

    /// <summary>Secondary text brush (axis ticks, captions, counts).</summary>
    public static readonly StyledProperty<IBrush> SecondaryTextBrushProperty =
        AvaloniaProperty.Register<BoxChart, IBrush>(nameof(SecondaryTextBrush), PoolChartDefaults.SecondaryText);

    /// <summary>Grid line brush.</summary>
    public static readonly StyledProperty<IBrush> GridBrushProperty =
        AvaloniaProperty.Register<BoxChart, IBrush>(nameof(GridBrush), PoolChartDefaults.Grid);

    /// <summary>Axis baseline and tick mark brush.</summary>
    public static readonly StyledProperty<IBrush> AxisBrushProperty =
        AvaloniaProperty.Register<BoxChart, IBrush>(nameof(AxisBrush), PoolChartDefaults.Axis);

    /// <summary>Tooltip card background.</summary>
    public static readonly StyledProperty<IBrush> TooltipBackgroundBrushProperty =
        AvaloniaProperty.Register<BoxChart, IBrush>(nameof(TooltipBackgroundBrush), PoolChartDefaults.TooltipBackground);

    /// <summary>Tooltip card border.</summary>
    public static readonly StyledProperty<IBrush> TooltipBorderBrushProperty =
        AvaloniaProperty.Register<BoxChart, IBrush>(nameof(TooltipBorderBrush), PoolChartDefaults.TooltipBorder);

    private static readonly StyledProperty<double> RevealProgressProperty =
        AvaloniaProperty.Register<BoxChart, double>("RevealProgress", 1d);

    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);

    private readonly TooltipLayer _tooltip;

    private CancellationTokenSource? _revealCts;

    /// <summary>Creates an empty box plot.</summary>
    public BoxChart()
    {
        _tooltip = new TooltipLayer(this);
        VisualChildren.Add(_tooltip);
        LogicalChildren.Add(_tooltip);
        ClipToBounds = true;
        Focusable = false;
    }

    static BoxChart()
    {
        AffectsRender<BoxChart>(
            DataProperty,
            ShowPointsProperty,
            ShowMeanProperty,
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
    public BoxPlotData? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <inheritdoc cref="ShowPointsProperty"/>
    public bool ShowPoints
    {
        get => GetValue(ShowPointsProperty);
        set => SetValue(ShowPointsProperty, value);
    }

    /// <inheritdoc cref="ShowMeanProperty"/>
    public bool ShowMean
    {
        get => GetValue(ShowMeanProperty);
        set => SetValue(ShowMeanProperty, value);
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

    /// <summary>The whole plot takes the pointer so every group column can show its hover card.</summary>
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
        if (Data is { Groups.Count: > 0 } && GetValue(RevealProgressProperty) < 1d)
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
        var hit = HitTestGroup(point);
        var inside = hit >= 0;
        var changed = hit != _hoverGroup || inside != _pointerInside;
        _pointerInside = inside;

        if (changed)
        {
            _hoverGroup = hit;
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
        var changed = _hoverGroup != -1;
        _hoverGroup = -1;
        if (changed)
        {
            Cursor = Cursor.Default;
            InvalidateVisual();
        }

        _tooltip.InvalidateVisual();
    }

    /// <summary>Finds the group column under the pointer, including its caption below the plot.</summary>
    private int HitTestGroup(Point point)
    {
        var data = Data;
        if (data is null || data.Groups.Count == 0 || _groupCount <= 0
            || _plotRight <= _plotLeft
            || point.X < _plotLeft || point.X > _plotRight)
        {
            return -1;
        }

        if (point.Y < _plotTop - 8d || point.Y > Bounds.Height - 2d)
        {
            return -1;
        }

        var slot = (_plotRight - _plotLeft) / _groupCount;
        if (slot <= 1e-6d)
        {
            return -1;
        }

        var index = (int)((point.X - _plotLeft) / slot);
        return Math.Clamp(index, 0, Math.Min(_groupCount, data.Groups.Count) - 1);
    }

    private void StartReveal()
    {
        _revealCts?.Cancel();
        _revealCts?.Dispose();
        _revealCts = null;

        var data = Data;
        if (data is null || data.Groups.Count == 0 || !this.IsAttachedToVisualTree() || TopLevel.GetTopLevel(this) is null)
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
        private readonly BoxChart _owner;

        public TooltipLayer(BoxChart owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context) => _owner.RenderTooltip(context);
    }
}
