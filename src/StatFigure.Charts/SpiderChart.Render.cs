using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Spider;
using StatFigure.Core.Charts.Waterfall;

namespace StatFigure.Charts;

/// <summary>Layout and painting of <see cref="SpiderChart"/>.</summary>
public sealed partial class SpiderChart
{
    private const double PadX = 14d;
    private const double PadTop = 10d;
    private const double PadBottom = 8d;
    private const double BottomArea = 52d;

    private static readonly Color s_zeroLineColor = Color.Parse("#94A3B8");
    private static readonly Color s_baselineMarkerColor = Color.Parse("#475569");
    private static readonly string s_yAxisTitle = "相对基线变化（%）";
    private static readonly string s_xAxisTitle = "研究日（天）";

    private double _plotLeft;
    private double _plotTop;
    private double _plotRight;
    private double _plotBottom;
    private double _legendTop;
    private double _legendHeight;
    private double _xMin;
    private double _xMax = 1d;
    private double _yMin;
    private double _yMax = 1d;
    private double[] _xTicks = [0d, 1d];
    private double[] _yTicks = [0d, 1d];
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
        if (data is null || data.Subjects.Count == 0)
        {
            DrawEmpty(new AvaloniaChartSurface(context), width, height);
            return;
        }

        RenderChart(new AvaloniaChartSurface(context), data, width, height, export: false);
    }

    /// <summary>Paints the chart into any <see cref="IChartSurface"/>; export mode skips hover overlays.</summary>
    private void RenderChart(IChartSurface surface, SpiderPlotData data, double width, double height, bool export)
    {
        ComputeLayout(data, width, height);

        if (IsLegendVisible)
        {
            DrawLegend(surface, data, width);
        }

        DrawBackground(surface);
        DrawThresholdLines(surface);
        if (!export)
        {
            DrawHoverGuide(surface, data);
        }

        DrawAxes(surface, width);
        DrawSeries(surface, data);
        DrawThresholdPills(surface);
    }

    private void ComputeLayout(SpiderPlotData data, double width, double height)
    {
        _legendTop = PadTop;
        _legendHeight = IsLegendVisible ? 28d : 0d;
        var legendGap = IsLegendVisible ? 6d : 0d;

        (_yMin, _yMax, _yTicks) = WaterfallChart.BuildScale(data.MinPercentChange, data.MaxPercentChange, ShowThresholds);
        (_xMin, _xMax, _xTicks) = BuildTimeScale(data.MinTimeDays, data.MaxTimeDays);

        var widestTick = 0d;
        foreach (var tick in _yTicks)
        {
            widestTick = Math.Max(widestTick, Label(SpiderPlotData.FormatTickPercent(tick), 11.5d, SecondaryTextBrush).Width);
        }

        var gutter = Math.Clamp(widestTick + 34d, 62d, 130d);
        _plotLeft = PadX + gutter;
        _plotRight = Math.Max(_plotLeft + 80d, width - PadX - 14d);
        _plotTop = PadTop + _legendHeight + legendGap;
        _plotBottom = Math.Max(_plotTop + 100d, height - PadBottom - BottomArea);
    }

    /// <summary>Picks a readable study-day axis starting at the baseline (day 0 when no negative times exist).</summary>
    internal static (double Min, double Max, double[] Ticks) BuildTimeScale(double minValue, double maxValue)
    {
        if (!double.IsFinite(minValue))
        {
            minValue = 0d;
        }

        if (!double.IsFinite(maxValue))
        {
            maxValue = 0d;
        }

        if (minValue > maxValue)
        {
            (minValue, maxValue) = (maxValue, minValue);
        }

        var low = Math.Min(0d, minValue);
        var high = Math.Max(0d, maxValue);
        if (high - low < 1e-6d)
        {
            high = low + 100d;
        }

        var span = high - low;
        var paddedHigh = high + span * 0.04d;
        var targetSpan = paddedHigh - low;
        double[] steps = [1d, 2d, 5d, 10d, 20d, 25d, 50d, 100d, 200d, 250d, 500d, 1000d, 2000d, 5000d];
        var step = 0d;
        foreach (var candidate in steps)
        {
            if (targetSpan / candidate <= 6d)
            {
                step = candidate;
                break;
            }
        }

        if (step == 0d)
        {
            var magnitude = Math.Pow(10d, Math.Floor(Math.Log10(targetSpan / 6d)));
            step = Math.Max(1d, magnitude);
            while (targetSpan / step > 6d)
            {
                step *= 2d;
            }
        }

        var min = Math.Floor(low / step + 1e-9d) * step;
        var max = Math.Ceiling(paddedHigh / step - 1e-9d) * step;
        if (max <= high)
        {
            max += step;
        }

        var count = (int)Math.Round((max - min) / step) + 1;
        var ticks = new double[count];
        for (var i = 0; i < count; i++)
        {
            ticks[i] = min + i * step;
        }

        return (min, max, ticks);
    }

    private double X(double timeDays) => _plotLeft + (timeDays - _xMin) / (_xMax - _xMin) * (_plotRight - _plotLeft);

    private double Y(double percentChange) => _plotBottom - (percentChange - _yMin) / (_yMax - _yMin) * (_plotBottom - _plotTop);

    private void DrawEmpty(IChartSurface surface, double width, double height)
    {
        var text = Label(EmptyLabel, 13d, SecondaryTextBrush);
        surface.DrawText(text, new Point((width - text.Width) / 2d, (height - text.Height) / 2d));
    }

    private void DrawLegend(IChartSurface surface, SpiderPlotData data, double width)
    {
        var centerY = _legendTop + _legendHeight / 2d;
        var x = PadX;
        var limit = width - PadX;

        foreach (var category in Enum.GetValues<ResponseCategory>())
        {
            var count = data.CountCategory(category);
            if (count == 0)
            {
                continue;
            }

            var color = PoolChartDefaults.ResponseColor(category);
            var code = PoolChartDefaults.ResponseCode(category);
            var label = Label($"{code} {ResponseCategories.Label(category)} {count}", 12.5d, TextBrush, FontWeight.Medium);
            var itemWidth = 24d + label.Width;
            if (x + itemWidth > limit)
            {
                break;
            }

            var colorBrush = new ImmutableSolidColorBrush(color);
            var swatchPen = new ImmutablePen(colorBrush, 2.2d, lineCap: PenLineCap.Round);
            surface.DrawLine(swatchPen, new Point(x, centerY), new Point(x + 18d, centerY));
            surface.DrawEllipse(
                new ImmutableSolidColorBrush(Colors.White),
                new ImmutablePen(colorBrush, 1.6d),
                new Point(x + 9d, centerY),
                2.8d,
                2.8d);
            surface.DrawText(label, new Point(x + 24d, centerY - label.Height / 2d));
            x += itemWidth + 16d;
        }

        if (!ShowThresholds)
        {
            return;
        }

        var caption = Label("RECIST 阈值 -30% / +20%", 12d, SecondaryTextBrush);
        var keyX = x + 2d;
        var required = 14d + 22d + 8d + caption.Width;
        if (keyX + required > limit)
        {
            return;
        }

        surface.DrawLine(new Pen(AxisBrush, 1d), new Point(keyX, centerY - 8d), new Point(keyX, centerY + 8d));
        var cursor = keyX + 14d;
        var dashPen = new Pen(
            new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(PoolChartDefaults.MarkerPartialResponse, 0.8d)),
            1.5d,
            new DashStyle([4d, 3d], 0d));
        surface.DrawLine(dashPen, new Point(cursor, centerY), new Point(cursor + 22d, centerY));
        surface.DrawText(caption, new Point(cursor + 28d, centerY - caption.Height / 2d));
    }

    private void DrawBackground(IChartSurface surface)
    {
        var gridPen = new Pen(GridBrush, 1d);
        foreach (var tick in _xTicks)
        {
            if (Math.Abs(tick - _xMin) < 1e-9d)
            {
                continue;
            }

            var x = X(tick);
            if (x < _plotLeft - 0.5d || x > _plotRight + 0.5d)
            {
                continue;
            }

            surface.DrawLine(gridPen, new Point(x, _plotTop), new Point(x, _plotBottom));
        }

        foreach (var tick in _yTicks)
        {
            if (Math.Abs(tick) < 1e-9d)
            {
                continue;
            }

            var y = Y(tick);
            if (y < _plotTop - 0.5d || y > _plotBottom + 0.5d)
            {
                continue;
            }

            surface.DrawLine(gridPen, new Point(_plotLeft, y), new Point(_plotRight, y));
        }

        var zeroPen = new Pen(new ImmutableSolidColorBrush(s_zeroLineColor), 1.2d);
        surface.DrawLine(zeroPen, new Point(_plotLeft, Y(0d)), new Point(_plotRight, Y(0d)));

        var axisPen = new Pen(AxisBrush, 1d);
        surface.DrawLine(axisPen, new Point(_plotLeft, _plotTop), new Point(_plotLeft, _plotBottom));
        surface.DrawLine(axisPen, new Point(_plotLeft, _plotBottom), new Point(_plotRight, _plotBottom));
    }

    private void DrawThresholdLines(IChartSurface surface)
    {
        if (!ShowThresholds)
        {
            return;
        }

        DrawThresholdLine(surface, WaterfallThresholds.PartialResponsePercent, PoolChartDefaults.MarkerPartialResponse);
        DrawThresholdLine(surface, WaterfallThresholds.ProgressiveDiseasePercent, PoolChartDefaults.MarkerProgressiveDisease);
    }

    private void DrawThresholdLine(IChartSurface surface, double value, Color color)
    {
        var y = Y(value);
        if (y < _plotTop - 0.5d || y > _plotBottom + 0.5d)
        {
            return;
        }

        var pen = new Pen(
            new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.55d)),
            1.2d,
            new DashStyle([4d, 4d], 0d));
        surface.DrawLine(pen, new Point(_plotLeft, y), new Point(_plotRight, y));
    }

    private void DrawThresholdPills(IChartSurface surface)
    {
        if (!ShowThresholds)
        {
            return;
        }

        DrawThresholdPill(surface, WaterfallThresholds.PartialResponsePercent, PoolChartDefaults.MarkerPartialResponse);
        DrawThresholdPill(surface, WaterfallThresholds.ProgressiveDiseasePercent, PoolChartDefaults.MarkerProgressiveDisease);
    }

    private void DrawThresholdPill(IChartSurface surface, double value, Color color)
    {
        var y = Y(value);
        if (y < _plotTop - 0.5d || y > _plotBottom + 0.5d)
        {
            return;
        }

        var formatted = SpiderPlotData.FormatTickPercent(value);
        var text = Label(value > 0d ? $"+{formatted}" : formatted, 10.5d, new ImmutableSolidColorBrush(color), FontWeight.SemiBold);
        var width = text.Width + 14d;
        const double height = 18d;
        var x = _plotRight - width - 4d;
        var top = Math.Clamp(y - height / 2d, _plotTop + 1d, Math.Max(_plotTop + 1d, _plotBottom - height - 1d));
        var fill = new ImmutableSolidColorBrush(Colors.White);
        var pen = new ImmutablePen(new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.5d)), 1d);
        surface.DrawRectangle(fill, pen, new RoundedRect(new Rect(x, top, width, height), height / 2d));
        surface.DrawText(text, new Point(x + (width - text.Width) / 2d, top + (height - text.Height) / 2d));
    }

    private void DrawHoverGuide(IChartSurface surface, SpiderPlotData data)
    {
        if (_hoverSubject < 0 || _hoverSubject >= data.Subjects.Count)
        {
            return;
        }

        var subject = data.Subjects[_hoverSubject];
        if (_hoverPoint < 0 || _hoverPoint >= subject.Points.Count)
        {
            return;
        }

        var point = subject.Points[_hoverPoint];
        var x = X(point.TimeDays);
        if (x < _plotLeft - 0.5d || x > _plotRight + 0.5d)
        {
            return;
        }

        var color = PoolChartDefaults.ResponseColor(subject.Category);
        var pen = new Pen(new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.5d)), 1.1d, new DashStyle([3d, 3d], 0d));
        surface.DrawLine(pen, new Point(x, _plotTop), new Point(x, _plotBottom));
    }

    private void DrawAxes(IChartSurface surface, double width)
    {
        var axisPen = new Pen(AxisBrush, 1d);

        // X axis ticks and study-day labels.
        foreach (var tick in _xTicks)
        {
            var x = X(tick);
            if (x < _plotLeft - 0.5d || x > _plotRight + 0.5d)
            {
                continue;
            }

            surface.DrawLine(axisPen, new Point(x, _plotBottom), new Point(x, _plotBottom + 4d));
            var isZero = Math.Abs(tick) < 1e-9d;
            var label = Label(
                SpiderPlotData.FormatDay(tick),
                11.5d,
                isZero ? TextBrush : SecondaryTextBrush,
                isZero ? FontWeight.SemiBold : FontWeight.Normal);
            var labelX = Math.Clamp(x - label.Width / 2d, PadX, Math.Max(PadX, width - PadX - label.Width));
            surface.DrawText(label, new Point(labelX, _plotBottom + 8d));
        }

        var xTitle = Label(s_xAxisTitle, 12d, SecondaryTextBrush);
        surface.DrawText(xTitle, new Point((_plotLeft + _plotRight) / 2d - xTitle.Width / 2d, _plotBottom + 30d));

        // Y axis ticks, percent labels and rotated title.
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
                SpiderPlotData.FormatTickPercent(tick),
                11.5d,
                isZero ? TextBrush : SecondaryTextBrush,
                isZero ? FontWeight.SemiBold : FontWeight.Normal);
            surface.DrawText(label, new Point(_plotLeft - 8d - label.Width, y - label.Height / 2d));
        }

        var yTitle = Label(s_yAxisTitle, 11.5d, SecondaryTextBrush);
        var centerX = PadX + 4d;
        var centerY = _plotTop + (_plotBottom - _plotTop) / 2d;
        using (surface.PushTransform(Matrix.CreateRotation(-Math.PI / 2d) * Matrix.CreateTranslation(centerX - yTitle.Height / 2d, centerY + yTitle.Width / 2d)))
        {
            surface.DrawText(yTitle, new Point(0d, 0d));
        }
    }

    private void DrawSeries(IChartSurface surface, SpiderPlotData data)
    {
        var subjects = data.Subjects;
        var reveal = Math.Clamp(CurrentReveal, 0d, 1d);
        var revealX = _plotLeft + (_plotRight - _plotLeft) * EaseOut(reveal);
        var hasFocus = _hoverSubject >= 0 && _hoverSubject < subjects.Count;
        var markerVisibleX = revealX + 0.5d;

        var clip = new Rect(
            _plotLeft - 8d,
            _plotTop - 12d,
            Math.Max(14d, revealX - _plotLeft + 14d),
            _plotBottom - _plotTop + 24d);
        using (surface.PushClip(clip))
        {
            for (var pass = 0; pass < 2; pass++)
            {
                for (var i = 0; i < subjects.Count; i++)
                {
                    var hovered = i == _hoverSubject;
                    if (pass == 0)
                    {
                        if (hovered)
                        {
                            continue;
                        }
                    }
                    else if (!hovered)
                    {
                        continue;
                    }

                    DrawSubject(surface, subjects[i], i, hovered, hasFocus && !hovered, markerVisibleX);
                }
            }

            DrawBaselineMarker(surface);
        }
    }

    private void DrawSubject(IChartSurface surface, SpiderSubject subject, int subjectIndex, bool hovered, bool dimmed, double markerVisibleX)
    {
        var points = subject.Points;
        if (points.Count == 0)
        {
            return;
        }

        var color = PoolChartDefaults.ResponseColor(subject.Category);
        using (surface.PushOpacity(dimmed ? 0.22d : 1d))
        {
            var path = new ChartPath().MoveTo(new Point(X(points[0].TimeDays), Y(points[0].PercentChange)), filled: false);
            for (var i = 1; i < points.Count; i++)
            {
                path.LineTo(new Point(X(points[i].TimeDays), Y(points[i].PercentChange)));
            }

            var linePen = new ImmutablePen(
                new ImmutableSolidColorBrush(color),
                hovered ? 3d : 2d,
                lineCap: PenLineCap.Round,
                lineJoin: PenLineJoin.Round);
            surface.DrawPath(path, null, linePen);

            var fill = new ImmutableSolidColorBrush(color);
            for (var i = 0; i < points.Count; i++)
            {
                if (points[i].IsBaseline)
                {
                    continue;
                }

                var center = new Point(X(points[i].TimeDays), Y(points[i].PercentChange));
                if (center.X > markerVisibleX)
                {
                    continue;
                }

                var isHoverPoint = hovered && subjectIndex == _hoverSubject && i == _hoverPoint;
                if (isHoverPoint)
                {
                    surface.DrawEllipse(
                        new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.18d)),
                        null,
                        center,
                        11d,
                        11d);
                }

                var radius = isHoverPoint ? 5.2d : hovered ? 4d : 3d;
                var stroke = new ImmutablePen(new ImmutableSolidColorBrush(Colors.White), isHoverPoint ? 2d : hovered ? 1.8d : 1.2d);
                surface.DrawEllipse(fill, stroke, center, radius, radius);
            }
        }
    }

    private void DrawBaselineMarker(IChartSurface surface)
    {
        var center = new Point(X(0d), Y(0d));
        if (center.X < _plotLeft - 8d || center.X > _plotRight + 8d || center.Y < _plotTop - 8d || center.Y > _plotBottom + 8d)
        {
            return;
        }

        surface.DrawEllipse(
            new ImmutableSolidColorBrush(Colors.White),
            new ImmutablePen(new ImmutableSolidColorBrush(s_baselineMarkerColor), 1.8d),
            center,
            4.2d,
            4.2d);
    }

    private static double EaseOut(double t) => 1d - Math.Pow(1d - t, 3d);

    /// <summary>Measured text for the chart renderer (works on screen and in SVG export).</summary>
    private ChartText Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal)
        => ChartTextFactory.Create(TextElement.GetFontFamily(this), text, size, brush, weight);
}
