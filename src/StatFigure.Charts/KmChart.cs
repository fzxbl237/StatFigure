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
using StatFigure.Core.Charts.Km;

namespace StatFigure.Charts;

/// <summary>
/// Kaplan-Meier survival chart: one step curve per treatment group with optional Greenwood 95% confidence ribbons,
/// censoring marks, median survival reference lines, a number-at-risk table and a hover crosshair with a detail card.
/// The control is fully custom-drawn and takes every colour from styled properties.
/// </summary>
public sealed partial class KmChart : Control, ICustomHitTest
{
    /// <summary>The Kaplan-Meier data to draw; <see langword="null"/> or empty shows <see cref="EmptyLabel"/>.</summary>
    public static readonly StyledProperty<KmPlotData?> DataProperty =
        AvaloniaProperty.Register<KmChart, KmPlotData?>(nameof(Data));

    /// <summary>Draws the pointwise 95% confidence ribbon around each curve (default true).</summary>
    public static readonly StyledProperty<bool> ShowConfidenceIntervalProperty =
        AvaloniaProperty.Register<KmChart, bool>(nameof(ShowConfidenceInterval), true);

    /// <summary>Draws the number-at-risk table under the x axis (default true).</summary>
    public static readonly StyledProperty<bool> ShowRiskTableProperty =
        AvaloniaProperty.Register<KmChart, bool>(nameof(ShowRiskTable), true);

    /// <summary>Shows the legend row above the plot (default true).</summary>
    public static readonly StyledProperty<bool> IsLegendVisibleProperty =
        AvaloniaProperty.Register<KmChart, bool>(nameof(IsLegendVisible), true);

    /// <summary>Message shown when there is no data.</summary>
    public static readonly StyledProperty<string> EmptyLabelProperty =
        AvaloniaProperty.Register<KmChart, string>(nameof(EmptyLabel), "暂无可展示的数据");

    /// <summary>Categorical palette for treatment groups; <see langword="null"/> uses <see cref="PoolChartDefaults.SeriesColors"/>.</summary>
    public static readonly StyledProperty<IReadOnlyList<Color>?> PaletteProperty =
        AvaloniaProperty.Register<KmChart, IReadOnlyList<Color>?>(nameof(Palette));

    /// <summary>Primary text brush (axis values, hovered values, tooltip).</summary>
    public static readonly StyledProperty<IBrush> TextBrushProperty =
        AvaloniaProperty.Register<KmChart, IBrush>(nameof(TextBrush), PoolChartDefaults.Text);

    /// <summary>Secondary text brush (axis ticks, legend captions, risk table labels).</summary>
    public static readonly StyledProperty<IBrush> SecondaryTextBrushProperty =
        AvaloniaProperty.Register<KmChart, IBrush>(nameof(SecondaryTextBrush), PoolChartDefaults.SecondaryText);

    /// <summary>Grid line brush.</summary>
    public static readonly StyledProperty<IBrush> GridBrushProperty =
        AvaloniaProperty.Register<KmChart, IBrush>(nameof(GridBrush), PoolChartDefaults.Grid);

    /// <summary>Axis baseline and tick mark brush.</summary>
    public static readonly StyledProperty<IBrush> AxisBrushProperty =
        AvaloniaProperty.Register<KmChart, IBrush>(nameof(AxisBrush), PoolChartDefaults.Axis);

    /// <summary>Tooltip card background.</summary>
    public static readonly StyledProperty<IBrush> TooltipBackgroundBrushProperty =
        AvaloniaProperty.Register<KmChart, IBrush>(nameof(TooltipBackgroundBrush), PoolChartDefaults.TooltipBackground);

    /// <summary>Tooltip card border.</summary>
    public static readonly StyledProperty<IBrush> TooltipBorderBrushProperty =
        AvaloniaProperty.Register<KmChart, IBrush>(nameof(TooltipBorderBrush), PoolChartDefaults.TooltipBorder);

    private static readonly StyledProperty<double> RevealProgressProperty =
        AvaloniaProperty.Register<KmChart, double>("RevealProgress", 1d);

    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);

    private readonly TooltipLayer _tooltip;

    private CancellationTokenSource? _revealCts;

    /// <summary>Creates an empty Kaplan-Meier chart.</summary>
    public KmChart()
    {
        _tooltip = new TooltipLayer(this);
        VisualChildren.Add(_tooltip);
        LogicalChildren.Add(_tooltip);
        ClipToBounds = true;
        Focusable = false;
    }

    static KmChart()
    {
        AffectsRender<KmChart>(
            DataProperty,
            ShowConfidenceIntervalProperty,
            ShowRiskTableProperty,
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
    public KmPlotData? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <inheritdoc cref="ShowConfidenceIntervalProperty"/>
    public bool ShowConfidenceInterval
    {
        get => GetValue(ShowConfidenceIntervalProperty);
        set => SetValue(ShowConfidenceIntervalProperty, value);
    }

    /// <inheritdoc cref="ShowRiskTableProperty"/>
    public bool ShowRiskTable
    {
        get => GetValue(ShowRiskTableProperty);
        set => SetValue(ShowRiskTableProperty, value);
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

    /// <summary>The whole box takes the pointer so the hover crosshair tracks anywhere over the plot.</summary>
    bool ICustomHitTest.HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 680d : availableSize.Width;
        var height = double.IsInfinity(availableSize.Height) ? 420d : availableSize.Height;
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
        _pointer = point;

        // Median annotations take priority over the time crosshair: hovering the marker or its label opens the
        // median / 95% CI popup.
        var medianHit = HitMedian(point);
        if (medianHit != _medianHoverGroup)
        {
            _medianHoverGroup = medianHit;
            Cursor = medianHit >= 0 ? s_handCursor : Cursor.Default;
        }

        var plotWidth = _plotRight - _plotLeft;
        var plotHeight = _plotBottom - _plotTop;
        var inside = plotWidth > 1d && plotHeight > 1d
            && point.X >= _plotLeft - 6d && point.X <= _plotRight + 6d
            && point.Y >= _plotTop - 6d && point.Y <= _plotBottom + 6d;

        if (inside)
        {
            _pointerInside = true;
            _hoverTime = Math.Clamp((point.X - _plotLeft) / plotWidth * _xMax, 0d, _xMax);
        }
        else
        {
            _pointerInside = false;
        }

        InvalidateVisual();
        _tooltip.InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ClearHover();
    }

    private void ClearHover()
    {
        var hadMedianHover = _medianHoverGroup >= 0;
        _medianHoverGroup = -1;
        _medianHits.Clear();
        Cursor = Cursor.Default;

        if (!_pointerInside && !hadMedianHover)
        {
            return;
        }

        _pointerInside = false;
        InvalidateVisual();
        _tooltip.InvalidateVisual();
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
            Duration = TimeSpan.FromMilliseconds(780),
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
        private readonly KmChart _owner;

        public TooltipLayer(KmChart owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context) => _owner.RenderTooltip(context);
    }
}
