using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Box;

namespace StatFigure.Charts;

/// <summary>Layout and painting of <see cref="BoxChart"/>.</summary>
public sealed partial class BoxChart
{
    private const double PadX = 14d;
    private const double PadTop = 8d;
    private const double PadBottom = 8d;
    private const double BottomArea = 50d;

    private double _plotLeft;
    private double _plotTop;
    private double _plotRight;
    private double _plotBottom;
    private double _yMin;
    private double _yMax = 1d;
    private double[] _yTicks = [0d, 1d];
    private int _groupCount;
    private double _revealOverride = -1d;

    private double CurrentReveal => _revealOverride >= 0d ? _revealOverride : GetValue(RevealProgressProperty);

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 1d || height <= 1d)
        {
            return;
        }

        var data = Data;
        if (data is null || data.Groups.Count == 0)
        {
            DrawEmpty(new AvaloniaChartSurface(context), width, height);
            return;
        }

        RenderChart(new AvaloniaChartSurface(context), data, width, height, export: false);
    }

    /// <summary>Paints the chart into any <see cref="IChartSurface"/>; export mode skips hover overlays.</summary>
    private void RenderChart(IChartSurface surface, BoxPlotData data, double width, double height, bool export)
    {
        ComputeLayout(data, width, height);

        if (!export && _hoverGroup >= 0 && _hoverGroup < _groupCount)
        {
            DrawHoverBand(surface);
        }

        DrawGridAndAxis(surface);
        DrawAxisTitle(surface, data);
        DrawYAxisLabels(surface);
        DrawGroups(surface, data, export);
        DrawGroupLabels(surface, data);
    }

    private void ComputeLayout(BoxPlotData data, double width, double height)
    {
        (_yMin, _yMax, _yTicks) = BuildValueScale(data.MinValue, data.MaxValue);

        var widestTick = 0d;
        foreach (var tick in _yTicks)
        {
            widestTick = Math.Max(widestTick, Label(BoxPlotData.FormatTick(tick), 11.5d, SecondaryTextBrush).Width);
        }

        var gutter = Math.Clamp(widestTick + 36d, 58d, 130d);
        _plotLeft = PadX + gutter;
        _plotRight = Math.Max(_plotLeft + 80d, width - PadX - 18d);
        _plotTop = PadTop + 6d;
        _plotBottom = Math.Max(_plotTop + 100d, height - PadBottom - BottomArea);
        _groupCount = data.Groups.Count;
    }

    /// <summary>Picks a readable linear value axis (nice 1 / 2 / 2.5 / 5 steps) covering the data with padding.</summary>
    internal static (double Min, double Max, double[] Ticks) BuildValueScale(double minValue, double maxValue)
    {
        if (!double.IsFinite(minValue) || !double.IsFinite(maxValue))
        {
            minValue = 0d;
            maxValue = 1d;
        }

        if (minValue > maxValue)
        {
            (minValue, maxValue) = (maxValue, minValue);
        }

        var nonNegative = minValue >= 0d;
        double low;
        double high;
        if (Math.Abs(maxValue - minValue) < 1e-9d)
        {
            var pad = Math.Max(Math.Abs(maxValue) * 0.1d, 1d);
            low = minValue - pad;
            high = maxValue + pad;
        }
        else
        {
            var pad = (maxValue - minValue) * 0.08d;
            low = minValue - pad;
            high = maxValue + pad;
        }

        if (nonNegative)
        {
            low = Math.Max(0d, low);
        }

        var span = Math.Max(high - low, 1e-9d);
        var rawStep = span / 5d;
        var magnitude = Math.Pow(10d, Math.Floor(Math.Log10(rawStep)));
        var normalized = rawStep / magnitude;
        var nice = normalized <= 1d ? 1d : normalized <= 2d ? 2d : normalized <= 2.5d ? 2.5d : normalized <= 5d ? 5d : 10d;
        var step = nice * magnitude;

        var min = Math.Floor(low / step + 1e-9d) * step;
        var max = Math.Ceiling(high / step - 1e-9d) * step;
        if (max <= high + 1e-9d)
        {
            max += step;
        }

        var count = Math.Max(2, (int)Math.Round((max - min) / step) + 1);
        var ticks = new double[count];
        for (var i = 0; i < count; i++)
        {
            ticks[i] = min + i * step;
        }

        return (min, max, ticks);
    }

    private double Y(double value)
        => _plotBottom - (value - _yMin) / (_yMax - _yMin) * (_plotBottom - _plotTop);

    private double CenterX(int groupIndex)
    {
        var slot = (_plotRight - _plotLeft) / Math.Max(1, _groupCount);
        return _plotLeft + slot * (groupIndex + 0.5d);
    }

    private void DrawEmpty(IChartSurface surface, double width, double height)
    {
        var text = Label(EmptyLabel, 13d, SecondaryTextBrush);
        surface.DrawText(text, new Point((width - text.Width) / 2d, (height - text.Height) / 2d));
    }

    private void DrawHoverBand(IChartSurface surface)
    {
        var slot = (_plotRight - _plotLeft) / Math.Max(1, _groupCount);
        var left = _plotLeft + slot * _hoverGroup + 4d;
        var bandWidth = Math.Max(4d, slot - 8d);
        surface.DrawRectangle(
            PoolChartDefaults.HoverBand,
            null,
            new RoundedRect(new Rect(left, _plotTop, bandWidth, Math.Max(4d, _plotBottom - _plotTop)), 10d));
    }

    private void DrawGridAndAxis(IChartSurface surface)
    {
        var gridPen = new Pen(GridBrush, 1d);
        var axisPen = new Pen(AxisBrush, 1d);

        foreach (var tick in _yTicks)
        {
            var y = Y(tick);
            if (y < _plotTop - 0.5d || y > _plotBottom + 0.5d)
            {
                continue;
            }

            if (Math.Abs(tick - _yMin) > 1e-9d)
            {
                surface.DrawLine(gridPen, new Point(_plotLeft, y), new Point(_plotRight, y));
            }
        }

        surface.DrawLine(axisPen, new Point(_plotLeft, _plotTop), new Point(_plotLeft, _plotBottom));
        surface.DrawLine(axisPen, new Point(_plotLeft, _plotBottom), new Point(_plotRight, _plotBottom));
    }

    private void DrawYAxisLabels(IChartSurface surface)
    {
        var axisPen = new Pen(AxisBrush, 1d);
        foreach (var tick in _yTicks)
        {
            var y = Y(tick);
            if (y < _plotTop - 0.5d || y > _plotBottom + 0.5d)
            {
                continue;
            }

            surface.DrawLine(axisPen, new Point(_plotLeft - 4d, y), new Point(_plotLeft, y));
            var isZero = Math.Abs(tick) < 1e-9d;
            var label = Label(
                BoxPlotData.FormatTick(tick),
                11.5d,
                isZero ? TextBrush : SecondaryTextBrush,
                isZero ? FontWeight.SemiBold : FontWeight.Normal);
            surface.DrawText(label, new Point(_plotLeft - 8d - label.Width, y - label.Height / 2d));
        }
    }

    private void DrawAxisTitle(IChartSurface surface, BoxPlotData data)
    {
        var titleText = FormatAxisTitle(data);
        var title = Label(titleText, 11.5d, SecondaryTextBrush);
        var centerX = PadX + 4d;
        var centerY = _plotTop + (_plotBottom - _plotTop) / 2d;
        using (surface.PushTransform(Matrix.CreateRotation(-Math.PI / 2d) * Matrix.CreateTranslation(centerX - title.Height / 2d, centerY + title.Width / 2d)))
        {
            surface.DrawText(title, new Point(0d, 0d));
        }
    }

    private static string FormatAxisTitle(BoxPlotData data)
    {
        var name = string.IsNullOrWhiteSpace(data.ParameterName) ? data.ParameterCode : data.ParameterName.Trim();
        var unit = data.ValueUnit?.Trim() ?? string.Empty;
        if (unit.Length == 0 || name.Contains('(') || name.Contains('（'))
        {
            return name;
        }

        return $"{name}（{unit}）";
    }

    private void DrawGroups(IChartSurface surface, BoxPlotData data, bool export)
    {
        var reveal = Math.Clamp(export ? 1d : EaseOut(Math.Clamp(CurrentReveal, 0d, 1d)), 0d, 1d);
        var slot = (_plotRight - _plotLeft) / Math.Max(1, data.Groups.Count);
        var whiteBrush = new ImmutableSolidColorBrush(Colors.White);
        var hasFocus = !export && _hoverGroup >= 0;

        for (var g = 0; g < data.Groups.Count; g++)
        {
            var group = data.Groups[g];
            var hovered = !export && g == _hoverGroup;
            var color = PoolChartDefaults.SeriesColor(Palette, group.GroupIndex);
            var colorBrush = new ImmutableSolidColorBrush(color);
            var centerX = CenterX(g);
            var boxWidth = Math.Clamp(slot * 0.34d, 16d, 62d);
            var medianY = Y(group.Median);
            var opacity = (hasFocus && !hovered ? 0.32d : 1d) * (0.2d + 0.8d * reveal);

            double RevealY(double value) => medianY + (Y(value) - medianY) * reveal;

            using (surface.PushOpacity(opacity))
            {
                var whiskerPen = new ImmutablePen(colorBrush, hovered ? 1.9d : 1.6d, lineCap: PenLineCap.Round);
                var lowerY = RevealY(group.LowerWhisker);
                var upperY = RevealY(group.UpperWhisker);
                var capHalf = Math.Min(boxWidth * 0.28d, 12d);
                surface.DrawLine(whiskerPen, new Point(centerX, lowerY), new Point(centerX, upperY));
                surface.DrawLine(whiskerPen, new Point(centerX - capHalf, lowerY), new Point(centerX + capHalf, lowerY));
                surface.DrawLine(whiskerPen, new Point(centerX - capHalf, upperY), new Point(centerX + capHalf, upperY));

                var q1Y = RevealY(group.Q1);
                var q3Y = RevealY(group.Q3);
                var boxTop = Math.Min(q1Y, q3Y);
                var boxHeight = Math.Max(1d, Math.Abs(q3Y - q1Y));
                var fill = new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, hovered ? 0.24d : 0.16d));
                surface.DrawRectangle(
                    fill,
                    new ImmutablePen(colorBrush, hovered ? 2d : 1.5d),
                    new RoundedRect(new Rect(centerX - boxWidth / 2d, boxTop, boxWidth, boxHeight), 4d));

                surface.DrawLine(
                    new ImmutablePen(colorBrush, hovered ? 2.8d : 2.4d, lineCap: PenLineCap.Round),
                    new Point(centerX - boxWidth / 2d, medianY),
                    new Point(centerX + boxWidth / 2d, medianY));

                if (ShowMean)
                {
                    surface.DrawEllipse(
                        whiteBrush,
                        new ImmutablePen(colorBrush, 1.6d),
                        new Point(centerX, RevealY(group.Mean)),
                        3.2d,
                        3.2d);
                }

                if (ShowPoints)
                {
                    var values = group.Values;
                    var outliers = group.Outliers;
                    var outlierIndex = 0;
                    for (var p = 0; p < values.Count; p++)
                    {
                        var value = values[p];
                        var isOutlier = outlierIndex < outliers.Count && Math.Abs(outliers[outlierIndex] - value) < 1e-9d;
                        if (isOutlier)
                        {
                            outlierIndex++;
                        }

                        var x = centerX + DeterministicJitter(g, p) * boxWidth * 0.34d;
                        var point = new Point(x, RevealY(value));
                        if (isOutlier)
                        {
                            surface.DrawEllipse(whiteBrush, new ImmutablePen(colorBrush, 1.7d), point, 3.4d, 3.4d);
                        }
                        else
                        {
                            surface.DrawEllipse(
                                new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.5d)),
                                null,
                                point,
                                2.1d,
                                2.1d);
                        }
                    }
                }
                else
                {
                    for (var p = 0; p < group.Outliers.Count; p++)
                    {
                        var x = centerX + DeterministicJitter(g, p) * boxWidth * 0.34d;
                        surface.DrawEllipse(
                            whiteBrush,
                            new ImmutablePen(colorBrush, 1.7d),
                            new Point(x, RevealY(group.Outliers[p])),
                            3.4d,
                            3.4d);
                    }
                }
            }
        }
    }

    private void DrawGroupLabels(IChartSurface surface, BoxPlotData data)
    {
        var slot = (_plotRight - _plotLeft) / Math.Max(1, data.Groups.Count);
        var maxWidth = Math.Max(24d, slot - 10d);
        var family = TextElement.GetFontFamily(this);

        for (var g = 0; g < data.Groups.Count; g++)
        {
            var group = data.Groups[g];
            var slotLeft = _plotLeft + slot * g;
            var centerX = slotLeft + slot / 2d;
            var hovered = _hoverGroup == g;

            var name = Label(group.Group, 12d, TextBrush, hovered ? FontWeight.SemiBold : FontWeight.Medium);
            if (name.Width <= maxWidth)
            {
                surface.DrawText(name, new Point(centerX - name.Width / 2d, _plotBottom + 10d));
            }
            else
            {
                var block = ChartTextFactory.CreateBlock(
                    family,
                    group.Group,
                    12d,
                    TextBrush,
                    maxWidth,
                    1,
                    TextTrimming.CharacterEllipsis,
                    FontWeight.Medium);
                surface.DrawText(block, new Point(slotLeft + 5d, _plotBottom + 10d));
            }

            var countText = group.ObservationCount == group.SubjectCount
                ? $"n = {group.ObservationCount}"
                : $"n = {group.ObservationCount} · {group.SubjectCount} 例";
            var count = Label(countText, 10.5d, SecondaryTextBrush);
            surface.DrawText(count, new Point(centerX - count.Width / 2d, _plotBottom + 28d));
        }
    }

    /// <summary>Stable pseudo-random offset in [-1, 1] so point jitter is identical on screen and in exports.</summary>
    private static double DeterministicJitter(int group, int index)
    {
        var raw = Math.Sin((group + 1) * 12.9898d + (index + 1) * 78.233d) * 43758.5453d;
        var fraction = raw - Math.Floor(raw);
        return (fraction - 0.5d) * 2d;
    }

    private static double EaseOut(double t) => 1d - Math.Pow(1d - t, 3d);

    /// <summary>Measured text for the chart renderer (works on screen and in SVG export).</summary>
    private ChartText Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal)
        => ChartTextFactory.Create(TextElement.GetFontFamily(this), text, size, brush, weight);
}
