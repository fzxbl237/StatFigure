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
using StatFigure.Core.Charts.Forest;

namespace StatFigure.Charts;

/// <summary>
/// Forest plot: one comparison row per overall population and subgroup stratum with experimental / reference event
/// counts, Peto hazard ratio with 95% confidence interval on a log axis, a dashed hazard-ratio-of-1 reference line and
/// per-dimension interaction p values. Hovering a row highlights it and shows a detail card. Fully custom-drawn;
/// every colour comes from styled properties.
/// </summary>
public sealed partial class ForestChart : Control, ICustomHitTest
{
    /// <summary>The forest data to draw; <see langword="null"/> or empty shows <see cref="EmptyLabel"/>.</summary>
    public static readonly StyledProperty<ForestPlotData?> DataProperty =
        AvaloniaProperty.Register<ForestChart, ForestPlotData?>(nameof(Data));

    /// <summary>Shows the "交互作用 P = …" caption on subgroup dimension header rows (default true).</summary>
    public static readonly StyledProperty<bool> ShowInteractionPProperty =
        AvaloniaProperty.Register<ForestChart, bool>(nameof(ShowInteractionP), true);

    /// <summary>Message shown when there is no data.</summary>
    public static readonly StyledProperty<string> EmptyLabelProperty =
        AvaloniaProperty.Register<ForestChart, string>(nameof(EmptyLabel), "暂无可展示的数据");

    /// <summary>Primary text brush (labels, values, tooltip).</summary>
    public static readonly StyledProperty<IBrush> TextBrushProperty =
        AvaloniaProperty.Register<ForestChart, IBrush>(nameof(TextBrush), PoolChartDefaults.Text);

    /// <summary>Secondary text brush (column headers, axis ticks, captions).</summary>
    public static readonly StyledProperty<IBrush> SecondaryTextBrushProperty =
        AvaloniaProperty.Register<ForestChart, IBrush>(nameof(SecondaryTextBrush), PoolChartDefaults.SecondaryText);

    /// <summary>Grid line brush.</summary>
    public static readonly StyledProperty<IBrush> GridBrushProperty =
        AvaloniaProperty.Register<ForestChart, IBrush>(nameof(GridBrush), PoolChartDefaults.Grid);

    /// <summary>Axis baseline and tick mark brush.</summary>
    public static readonly StyledProperty<IBrush> AxisBrushProperty =
        AvaloniaProperty.Register<ForestChart, IBrush>(nameof(AxisBrush), PoolChartDefaults.Axis);

    /// <summary>Tooltip card background.</summary>
    public static readonly StyledProperty<IBrush> TooltipBackgroundBrushProperty =
        AvaloniaProperty.Register<ForestChart, IBrush>(nameof(TooltipBackgroundBrush), PoolChartDefaults.TooltipBackground);

    /// <summary>Tooltip card border.</summary>
    public static readonly StyledProperty<IBrush> TooltipBorderBrushProperty =
        AvaloniaProperty.Register<ForestChart, IBrush>(nameof(TooltipBorderBrush), PoolChartDefaults.TooltipBorder);

    private static readonly StyledProperty<double> RevealProgressProperty =
        AvaloniaProperty.Register<ForestChart, double>("RevealProgress", 1d);

    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);

    private readonly TooltipLayer _tooltip;

    private CancellationTokenSource? _revealCts;

    /// <summary>Creates an empty forest chart.</summary>
    public ForestChart()
    {
        _tooltip = new TooltipLayer(this);
        VisualChildren.Add(_tooltip);
        LogicalChildren.Add(_tooltip);
        ClipToBounds = true;
        Focusable = false;
    }

    static ForestChart()
    {
        AffectsRender<ForestChart>(
            DataProperty,
            ShowInteractionPProperty,
            EmptyLabelProperty,
            TextBrushProperty,
            SecondaryTextBrushProperty,
            GridBrushProperty,
            AxisBrushProperty,
            TooltipBackgroundBrushProperty,
            TooltipBorderBrushProperty,
            RevealProgressProperty);
    }

    /// <inheritdoc cref="DataProperty"/>
    public ForestPlotData? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <inheritdoc cref="ShowInteractionPProperty"/>
    public bool ShowInteractionP
    {
        get => GetValue(ShowInteractionPProperty);
        set => SetValue(ShowInteractionPProperty, value);
    }

    /// <inheritdoc cref="EmptyLabelProperty"/>
    public string EmptyLabel
    {
        get => GetValue(EmptyLabelProperty);
        set => SetValue(EmptyLabelProperty, value);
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

    /// <summary>The whole plot takes the pointer so every data row can show its hover card.</summary>
    bool ICustomHitTest.HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 760d : availableSize.Width;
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
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Data is { Rows.Count: > 0 } && GetValue(RevealProgressProperty) < 1d)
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
        var hit = HitTestRow(point);
        var inside = hit >= 0;
        var changed = hit != _hoverRow || inside != _pointerInside;
        _pointerInside = inside;

        if (changed)
        {
            _hoverRow = hit;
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
        var changed = _hoverRow != -1;
        _hoverRow = -1;
        if (changed)
        {
            Cursor = Cursor.Default;
            InvalidateVisual();
        }

        _tooltip.InvalidateVisual();
    }

    /// <summary>Finds the hoverable data row under the pointer; dimension header rows are ignored.</summary>
    private int HitTestRow(Point point)
    {
        if (_rowLayouts.Count == 0 || point.X < PadX - 4d || point.X > Bounds.Width - PadX + 4d)
        {
            return -1;
        }

        foreach (var layout in _rowLayouts)
        {
            if (!layout.IsDataRow)
            {
                continue;
            }

            if (point.Y >= layout.Top && point.Y < layout.Top + layout.Height)
            {
                return layout.Index;
            }
        }

        return -1;
    }

    private void StartReveal()
    {
        _revealCts?.Cancel();
        _revealCts?.Dispose();
        _revealCts = null;

        var data = Data;
        if (data is null || data.Rows.Count == 0 || !this.IsAttachedToVisualTree() || TopLevel.GetTopLevel(this) is null)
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
        private readonly ForestChart _owner;

        public TooltipLayer(ForestChart owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context) => _owner.RenderTooltip(context);
    }
}
