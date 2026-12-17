using System.Globalization;
using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Km;

namespace StatFigure.Charts;

/// <summary>Layout and painting of <see cref="KmChart"/>.</summary>
public sealed partial class KmChart
{
    private const double PadX = 14d;
    private const double PadTop = 10d;
    private const double PadBottom = 8d;
    private const double RiskRowHeight = 20d;
    private const double RiskHeaderHeight = 22d;

    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("zh-CN");
    private static readonly Color s_crosshairColor = Color.Parse("#64748B");

    private double _plotLeft;
    private double _plotTop;
    private double _plotRight;
    private double _plotBottom;
    private double _legendTop;
    private double _legendHeight;
    private double _xMax = 1d;
    private double _riskTop;
    private double _hoverTime;
    private double _revealOverride = -1d;
    private readonly List<MedianHit> _medianHits = [];
    private int _medianHoverGroup = -1;

    /// <summary>Hit area of one median annotation: the marker on the 50% line and its text label.</summary>
    private sealed record MedianHit(int GroupIndex, Point Marker, Rect LabelRect);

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
    private void RenderChart(IChartSurface surface, KmPlotData data, double width, double height, bool export)
    {
        ComputeLayout(data, width, height);
        if (IsLegendVisible)
        {
            DrawLegend(surface, data, width);
        }

        DrawPlotBackground(surface, data);
        DrawCurves(surface, data);
        if (!export)
        {
            DrawHover(surface, data);
        }

        DrawRiskTable(surface, data);
    }

    private void ComputeLayout(KmPlotData data, double width, double height)
    {
        _legendTop = PadTop;
        _legendHeight = IsLegendVisible ? 28d : 0d;
        var legendGap = IsLegendVisible ? 8d : 0d;

        // The gutter holds the y-axis tick labels and, when shown, the group names of the risk table.
        var widestGroup = 0d;
        foreach (var group in data.Groups)
        {
            widestGroup = Math.Max(widestGroup, Label(group.Name, 11.5d, SecondaryTextBrush, FontWeight.Medium).Width);
        }

        var widestYLabel = Label("100%", 11.5d, SecondaryTextBrush).Width;
        var riskLabelWidth = ShowRiskTable ? widestGroup + 28d : 0d;
        var gutter = Math.Clamp(Math.Max(widestYLabel + 12d, riskLabelWidth), 56d, 170d);

        _plotLeft = PadX + gutter;
        _plotRight = Math.Max(_plotLeft + 80d, width - PadX - 14d);

        var riskArea = ShowRiskTable ? RiskHeaderHeight + data.Groups.Count * RiskRowHeight + 2d : 44d;
        var bottomArea = 6d + 16d + 10d + riskArea;
        _plotTop = PadTop + _legendHeight + legendGap;
        _plotBottom = Math.Max(_plotTop + 100d, height - PadBottom - bottomArea);
        _riskTop = _plotBottom + 32d;

        _xMax = data.RiskTimes.Count > 0 ? data.RiskTimes[^1] : 1d;
        if (_xMax <= 0d)
        {
            _xMax = 1d;
        }

        // Hit areas of the median annotations (marker on the 50% line + label text).
        _medianHits.Clear();
        var y50 = Y(0.5d);
        for (var i = 0; i < data.Groups.Count; i++)
        {
            var group = data.Groups[i];
            if (group.MedianSurvival is not { } median)
            {
                continue;
            }

            var mx = X(median);
            var label = MedianLabel(data, group);
            var labelX = mx + 6d;
            if (labelX + label.Width > _plotRight)
            {
                labelX = mx - 6d - label.Width;
            }

            _medianHits.Add(new MedianHit(i, new Point(mx, y50), new Rect(labelX, y50 - 20d, label.Width, label.Height)));
        }
    }

    private ChartText MedianLabel(KmPlotData data, KmGroupCurve group)
        => Label(
            string.Create(CultureInfo.InvariantCulture, $"m{data.ParameterCode} {group.MedianSurvival ?? 0d:0.00}"),
            10.5d,
            TextBrush,
            FontWeight.SemiBold);

    /// <summary>Index into <see cref="KmPlotData.Groups"/> of the median annotation under a point, or -1.</summary>
    private int HitMedian(Point point)
    {
        foreach (var hit in _medianHits)
        {
            var dx = point.X - hit.Marker.X;
            var dy = point.Y - hit.Marker.Y;
            if (dx * dx + dy * dy <= 15d * 15d || hit.LabelRect.Inflate(5d).Contains(point))
            {
                return hit.GroupIndex;
            }
        }

        return -1;
    }

    private double X(double time) => _plotLeft + time / _xMax * (_plotRight - _plotLeft);

    private double Y(double survival) => _plotBottom - Math.Clamp(survival, 0d, 1d) * (_plotBottom - _plotTop);

    private void DrawEmpty(IChartSurface surface, double width, double height)
    {
        var text = Label(EmptyLabel, 13d, SecondaryTextBrush);
        surface.DrawText(text, new Point((width - text.Width) / 2d, (height - text.Height) / 2d));
    }

    private void DrawLegend(IChartSurface surface, KmPlotData data, double width)
    {
        var centerY = _legendTop + _legendHeight / 2d;
        var x = PadX;
        var limit = width - PadX;

        foreach (var group in data.Groups)
        {
            var color = PoolChartDefaults.SeriesColor(Palette, group.ColorIndex);
            var label = Label($"{group.Name} (n={group.SubjectCount})", 12.5d, TextBrush, FontWeight.Medium);
            var itemWidth = 22d + label.Width;
            if (x + itemWidth > limit)
            {
                break;
            }

            DrawStepGlyph(surface, x, centerY, color, 1d);
            surface.DrawText(label, new Point(x + 22d, centerY - label.Height / 2d));
            x += itemWidth + 16d;
        }

        var keyX = x + 2d;
        if (keyX + 60d > limit)
        {
            return;
        }

        surface.DrawLine(new Pen(AxisBrush, 1d), new Point(keyX, centerY - 8d), new Point(keyX, centerY + 8d));
        var cursor = keyX + 14d;

        // Censoring key: a plus mark.
        var markColor = PoolChartDefaults.CensoredKeyColor;
        DrawPlus(surface, cursor + 5d, centerY, markColor, 1.8d);
        var censorLabel = Label("删失", 12d, SecondaryTextBrush);
        surface.DrawText(censorLabel, new Point(cursor + 16d, centerY - censorLabel.Height / 2d));
        cursor += 16d + censorLabel.Width + 18d;

        if (ShowConfidenceInterval)
        {
            if (cursor + 66d > limit)
            {
                return;
            }

            var bandColor = PoolChartDefaults.WithAlpha(PoolChartDefaults.CensoredKeyColor, 0.18d);
            surface.DrawRectangle(
                new ImmutableSolidColorBrush(bandColor),
                null,
                new RoundedRect(new Rect(cursor, centerY - 5d, 18d, 10d), 3d));
            var ciLabel = Label("95% CI", 12d, SecondaryTextBrush);
            surface.DrawText(ciLabel, new Point(cursor + 24d, centerY - ciLabel.Height / 2d));
            cursor += 24d + ciLabel.Width + 18d;
        }

        if (data.Groups.Any(g => g.MedianSurvival.HasValue))
        {
            if (cursor + 100d > limit)
            {
                return;
            }

            var dashed = new Pen(
                new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(PoolChartDefaults.CensoredKeyColor, 0.85d)),
                1.3d,
                new DashStyle([3d, 3d], 0d));
            surface.DrawLine(dashed, new Point(cursor, centerY), new Point(cursor + 18d, centerY));
            var medianLabel = Label("中位生存期", 12d, SecondaryTextBrush);
            surface.DrawText(medianLabel, new Point(cursor + 24d, centerY - medianLabel.Height / 2d));
        }
    }

    /// <summary>Small step-curve glyph used as the legend swatch of a treatment group.</summary>
    private static void DrawStepGlyph(IChartSurface surface, double x, double centerY, Color color, double alpha)
    {
        var path = new ChartPath()
            .MoveTo(new Point(x, centerY + 4d), filled: false)
            .LineTo(new Point(x + 7d, centerY + 4d))
            .LineTo(new Point(x + 7d, centerY - 4d))
            .LineTo(new Point(x + 16d, centerY - 4d));

        var pen = new ImmutablePen(
            new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, alpha)),
            2.2d,
            lineCap: PenLineCap.Round,
            lineJoin: PenLineJoin.Round);
        surface.DrawPath(path, null, pen);
    }

    private void DrawPlotBackground(IChartSurface surface, KmPlotData data)
    {
        var gridPen = new Pen(GridBrush, 1d);
        var axisPen = new Pen(AxisBrush, 1d);

        // Horizontal grid and percentage labels.
        double[] levels = [0d, 0.25d, 0.5d, 0.75d, 1d];
        foreach (var level in levels)
        {
            var y = Y(level);
            if (level > 0d)
            {
                surface.DrawLine(gridPen, new Point(_plotLeft, y), new Point(_plotRight, y));
            }

            var label = Label($"{(int)Math.Round(level * 100d)}%", 11.5d, SecondaryTextBrush);
            surface.DrawText(label, new Point(_plotLeft - 10d - label.Width, y - label.Height / 2d));
        }

        // Vertical grid on the shared time ticks.
        foreach (var tick in data.RiskTimes)
        {
            if (tick <= 0d || tick >= _xMax)
            {
                continue;
            }

            var x = X(tick);
            surface.DrawLine(gridPen, new Point(x, _plotTop), new Point(x, _plotBottom));
        }

        // Axes.
        surface.DrawLine(axisPen, new Point(_plotLeft, _plotTop), new Point(_plotLeft, _plotBottom));
        surface.DrawLine(axisPen, new Point(_plotLeft, _plotBottom), new Point(_plotRight, _plotBottom));

        // Rotated y-axis title in the far-left padding.
        var title = Label("生存率", 11.5d, SecondaryTextBrush);
        var centerX = PadX + 4d;
        var centerY = _plotTop + (_plotBottom - _plotTop) / 2d;
        using (surface.PushTransform(Matrix.CreateRotation(-Math.PI / 2d) * Matrix.CreateTranslation(centerX - title.Height / 2d, centerY + title.Width / 2d)))
        {
            surface.DrawText(title, new Point(0d, 0d));
        }

        // X tick labels.
        var format = TickFormat(data.RiskTimes);
        foreach (var tick in data.RiskTimes)
        {
            var x = X(tick);
            surface.DrawLine(axisPen, new Point(x, _plotBottom), new Point(x, _plotBottom + 4d));
            var label = Label(tick.ToString(format, CultureInfo.InvariantCulture), 11.5d, SecondaryTextBrush);
            var labelX = Math.Clamp(x - label.Width / 2d, _plotLeft - 4d, _plotRight + 12d - label.Width);
            surface.DrawText(label, new Point(labelX, _plotBottom + 7d));
        }
    }

    private static string TickFormat(IReadOnlyList<double> ticks)
    {
        if (ticks.Count < 2)
        {
            return "0";
        }

        var step = ticks[1] - ticks[0];
        return step == Math.Floor(step) ? "0" : step < 1d ? "0.0" : "0.#";
    }

    private void DrawCurves(IChartSurface surface, KmPlotData data)
    {
        var reveal = EaseOut(Math.Clamp(CurrentReveal, 0d, 1d));
        if (reveal <= 0d)
        {
            return;
        }

        var plotWidth = _plotRight - _plotLeft;
        var clip = new Rect(_plotLeft - 2d, _plotTop - 8d, Math.Max(0d, plotWidth * reveal + 3d), _plotBottom - _plotTop + 16d);

        using (surface.PushClip(clip))
        {
            if (ShowConfidenceInterval)
            {
                foreach (var group in data.Groups)
                {
                    DrawConfidenceBand(surface, group);
                }
            }

            DrawMedianReferences(surface, data);

            foreach (var group in data.Groups)
            {
                DrawCurve(surface, group);
            }

            foreach (var group in data.Groups)
            {
                DrawCensorMarks(surface, group);
            }
        }
    }

    private void DrawConfidenceBand(IChartSurface surface, KmGroupCurve group)
    {
        var points = group.Points;
        if (points.Count < 2)
        {
            return;
        }

        var last = points[^1];
        var endTime = Math.Max(group.LastObservationTime, last.Time);
        var path = new ChartPath().MoveTo(new Point(X(points[0].Time), Y(points[0].Upper)));
        for (var i = 1; i < points.Count; i++)
        {
            path.LineTo(new Point(X(points[i].Time), Y(points[i - 1].Upper)));
            path.LineTo(new Point(X(points[i].Time), Y(points[i].Upper)));
        }

        // Extend the ribbon to the last observation, then walk the lower bound backwards.
        path.LineTo(new Point(X(endTime), Y(last.Upper)));
        path.LineTo(new Point(X(endTime), Y(last.Lower)));
        for (var i = points.Count - 1; i >= 1; i--)
        {
            path.LineTo(new Point(X(points[i].Time), Y(points[i - 1].Lower)));
            path.LineTo(new Point(X(points[i - 1].Time), Y(points[i - 1].Lower)));
        }

        path.Close();

        var color = PoolChartDefaults.SeriesColor(Palette, group.ColorIndex);
        surface.DrawPath(path, new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.13d)), null);
    }

    private void DrawMedianReferences(IChartSurface surface, KmPlotData data)
    {
        if (_medianHits.Count == 0)
        {
            return;
        }

        var y50 = Y(0.5d);
        var guideBrush = new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(s_crosshairColor, 0.55d));
        var guidePen = new Pen(guideBrush, 1.1d, new DashStyle([4d, 4d], 0d));
        surface.DrawLine(guidePen, new Point(_plotLeft, y50), new Point(_plotRight, y50));

        foreach (var hit in _medianHits)
        {
            var group = data.Groups[hit.GroupIndex];
            var color = PoolChartDefaults.SeriesColor(Palette, group.ColorIndex);
            var hovered = hit.GroupIndex == _medianHoverGroup;
            var mx = hit.Marker.X;

            var dropPen = new Pen(
                new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, hovered ? 0.95d : 0.7d)),
                hovered ? 1.8d : 1.3d,
                new DashStyle([4d, 3d], 0d));
            surface.DrawLine(dropPen, new Point(mx, y50), new Point(mx, _plotBottom));

            if (hovered)
            {
                surface.DrawEllipse(
                    new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.20d)),
                    null,
                    hit.Marker,
                    9.5d,
                    9.5d);
            }

            var radius = hovered ? 4.4d : 3.6d;
            surface.DrawEllipse(
                new ImmutableSolidColorBrush(color),
                new ImmutablePen(Brushes.White, 1.6d),
                hit.Marker,
                radius,
                radius);

            if (hovered)
            {
                surface.DrawRectangle(
                    new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.16d)),
                    null,
                    new RoundedRect(hit.LabelRect.Inflate(4d), 5d));
            }

            var label = MedianLabel(data, group);
            surface.DrawText(label, new Point(hit.LabelRect.X, hit.LabelRect.Y));
        }
    }

    private void DrawCurve(IChartSurface surface, KmGroupCurve group)
    {
        var points = group.Points;
        if (points.Count == 0)
        {
            return;
        }

        var last = points[^1];
        var endTime = Math.Max(group.LastObservationTime, last.Time);
        var path = new ChartPath().MoveTo(new Point(X(points[0].Time), Y(points[0].Survival)), filled: false);
        for (var i = 1; i < points.Count; i++)
        {
            path.LineTo(new Point(X(points[i].Time), Y(points[i - 1].Survival)));
            path.LineTo(new Point(X(points[i].Time), Y(points[i].Survival)));
        }

        path.LineTo(new Point(X(endTime), Y(last.Survival)));

        var color = PoolChartDefaults.SeriesColor(Palette, group.ColorIndex);
        var pen = new ImmutablePen(
            new ImmutableSolidColorBrush(color),
            2.3d,
            lineCap: PenLineCap.Round,
            lineJoin: PenLineJoin.Round);
        surface.DrawPath(path, null, pen);
    }

    private void DrawCensorMarks(IChartSurface surface, KmGroupCurve group)
    {
        if (group.CensorMarks.Count == 0)
        {
            return;
        }

        var color = PoolChartDefaults.SeriesColor(Palette, group.ColorIndex);
        foreach (var mark in group.CensorMarks)
        {
            DrawPlus(surface, X(mark.Time), Y(mark.Survival), color, 1.8d);
        }
    }

    private void DrawHover(IChartSurface surface, KmPlotData data)
    {
        if (!_pointerInside || _medianHoverGroup >= 0)
        {
            return;
        }

        var hx = X(_hoverTime);
        var crosshair = new Pen(new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(s_crosshairColor, 0.75d)), 1.1d, new DashStyle([3d, 3d], 0d));
        surface.DrawLine(crosshair, new Point(hx, _plotTop), new Point(hx, _plotBottom));

        foreach (var group in data.Groups)
        {
            if (_hoverTime > group.LastObservationTime + 1e-9d)
            {
                continue;
            }

            if (group.PointAt(_hoverTime) is not { } point)
            {
                continue;
            }

            var color = PoolChartDefaults.SeriesColor(Palette, group.ColorIndex);
            surface.DrawEllipse(
                new ImmutableSolidColorBrush(color),
                new ImmutablePen(Brushes.White, 2d),
                new Point(hx, Y(point.Survival)),
                4.2d,
                4.2d);
        }
    }

    private void DrawRiskTable(IChartSurface surface, KmPlotData data)
    {
        if (!ShowRiskTable)
        {
            var axisTitle = Label(data.ValueAxisTitle, 11.5d, SecondaryTextBrush);
            surface.DrawText(axisTitle, new Point((_plotLeft + _plotRight) / 2d - axisTitle.Width / 2d, _plotBottom + 28d));
            return;
        }

        var header = Label("风险人数", 11.5d, SecondaryTextBrush, FontWeight.SemiBold);
        surface.DrawText(header, new Point(PadX, _riskTop + 2d));

        var axisTitleRight = Label(data.ValueAxisTitle, 11.5d, SecondaryTextBrush);
        surface.DrawText(axisTitleRight, new Point(_plotRight - axisTitleRight.Width, _riskTop + 2d));

        for (var i = 0; i < data.Groups.Count; i++)
        {
            var group = data.Groups[i];
            var centerY = _riskTop + RiskHeaderHeight + i * RiskRowHeight + RiskRowHeight / 2d;
            var color = PoolChartDefaults.SeriesColor(Palette, group.ColorIndex);

            surface.DrawEllipse(new ImmutableSolidColorBrush(color), null, new Point(PadX + 4d, centerY), 3.5d, 3.5d);

            var name = Label(group.Name, 11.5d, TextBrush, FontWeight.Medium);
            surface.DrawText(name, new Point(PadX + 13d, centerY - name.Height / 2d));

            for (var j = 0; j < data.RiskTimes.Count && j < group.AtRisk.Count; j++)
            {
                var count = group.AtRisk[j];
                var brush = count == 0 ? SecondaryTextBrush : TextBrush;
                var weight = count == 0 ? FontWeight.Normal : FontWeight.Medium;
                var number = Label(count.ToString(CultureInfo.InvariantCulture), 12d, brush, weight);
                var x = X(data.RiskTimes[j]);
                surface.DrawText(number, new Point(x - number.Width / 2d, centerY - number.Height / 2d));
            }
        }
    }

    private static void DrawPlus(IChartSurface surface, double centerX, double centerY, Color color, double thickness)
    {
        var pen = new ImmutablePen(new ImmutableSolidColorBrush(color), thickness, lineCap: PenLineCap.Round);
        surface.DrawLine(pen, new Point(centerX - 4d, centerY), new Point(centerX + 4d, centerY));
        surface.DrawLine(pen, new Point(centerX, centerY - 4d), new Point(centerX, centerY + 4d));
    }

    private static double EaseOut(double t) => 1d - Math.Pow(1d - t, 3d);

    /// <summary>Measured text for the chart renderer (works on screen and in SVG export).</summary>
    private ChartText Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal)
        => ChartTextFactory.Create(TextElement.GetFontFamily(this), text, size, brush, weight);

    /// <summary>Formatted text used only by the interactive hover tooltip layer.</summary>
    private FormattedText Text(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal)
    {
        var family = TextElement.GetFontFamily(this);
        return new FormattedText(
            text,
            s_culture,
            FlowDirection.LeftToRight,
            new Typeface(family, FontStyle.Normal, weight),
            size,
            brush);
    }
}
