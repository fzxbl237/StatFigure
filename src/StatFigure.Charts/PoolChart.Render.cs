using System.Globalization;
using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.PoolPlot;

namespace StatFigure.Charts;

/// <summary>Layout and painting of <see cref="PoolChart"/>.</summary>
public sealed partial class PoolChart
{
    private const double PadX = 14d;
    private const double PadTop = 10d;
    private const double PadBottom = 8d;
    private const double RowStagger = 0.55d;

    private double _plotLeft;
    private double _plotTop;
    private double _plotRight;
    private double _plotBottom;
    private double _contentTop;
    private double _rowHeight;
    private double _barThickness;
    private double _xMax = 1d;
    private double _legendTop;
    private double _legendHeight;
    private double[] _ticks = [0d, 1d];
    private double _revealOverride = -1d;

    private readonly List<MarkerHit> _markerHits = [];

    private readonly record struct MarkerHit(double X, double Y, double Radius, int SubjectIndex, PoolPlotMarker Marker);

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
            _rowHeight = 0d;
            _contentTop = 0d;
            DrawEmpty(new AvaloniaChartSurface(context), width, height);
            return;
        }

        RenderChart(new AvaloniaChartSurface(context), data, width, height, export: false);
    }

    /// <summary>Paints the chart into any <see cref="IChartSurface"/>; export mode skips hover overlays and hit caching.</summary>
    private void RenderChart(
        IChartSurface surface,
        PoolPlotData data,
        double width,
        double height,
        bool export,
        IInteractiveSurface? interactive = null)
    {
        ComputeLayout(data, width, height);
        if (!export)
        {
            _markerHits.Clear();
        }

        if (IsLegendVisible)
        {
            DrawLegend(surface, data, width);
        }

        DrawLanes(surface, data, interactive);
        DrawBarsAndLabels(surface, data, export, interactive);
        DrawAxis(surface, data);
    }

    private void ComputeLayout(PoolPlotData data, double width, double height)
    {
        var count = data.Subjects.Count;
        _legendTop = PadTop;
        _legendHeight = IsLegendVisible ? 28d : 0d;
        var legendGap = IsLegendVisible ? 6d : 0d;

        var axisTitle = data.ValueAxisTitle;
        var tickArea = 22d;
        var titleArea = string.IsNullOrEmpty(axisTitle) ? 0d : 22d;

        var widestLabel = 0d;
        foreach (var subject in data.Subjects)
        {
            widestLabel = Math.Max(widestLabel, Label(subject.SubjectId, 12d, TextBrush).Width);
        }

        var gutter = Math.Clamp(widestLabel + 14d, 46d, 150d);
        _plotLeft = PadX + gutter;
        _plotRight = Math.Max(_plotLeft + 60d, width - PadX - 6d);
        _plotTop = PadTop + _legendHeight + legendGap;
        _plotBottom = Math.Max(_plotTop + 60d, height - PadBottom - tickArea - titleArea - 6d);

        var available = _plotBottom - _plotTop;
        _rowHeight = Math.Min(available / count, 56d);
        _contentTop = _plotTop + (available - _rowHeight * count) / 2d;
        _barThickness = Math.Min(20d, Math.Max(2d, _rowHeight * 0.46d));

        (_xMax, _ticks) = BuildScale(data.MaxDuration);
    }

    /// <summary>Picks a readable tick step for the duration axis and rounds the domain up to it.</summary>
    internal static (double Max, double[] Ticks) BuildScale(double maxValue)
    {
        if (double.IsNaN(maxValue) || maxValue <= 0d)
        {
            return (1d, [0d, 1d]);
        }

        var target = maxValue * 1.08d;
        double[] steps = [0.5d, 1d, 2d, 2.5d, 5d, 10d, 20d, 25d, 50d, 100d, 200d, 250d, 500d, 1000d];
        var step = 0d;
        foreach (var candidate in steps)
        {
            if (target / candidate <= 8d)
            {
                step = candidate;
                break;
            }
        }

        if (step == 0d)
        {
            var magnitude = Math.Pow(10d, Math.Floor(Math.Log10(target / 8d)));
            step = Math.Max(1d, magnitude);
            while (target / step > 8d)
            {
                step *= 2d;
            }
        }

        var max = Math.Ceiling(target / step - 1e-9d) * step;
        if (max <= maxValue)
        {
            max += step;
        }

        var count = (int)Math.Round(max / step) + 1;
        var ticks = new double[count];
        for (var i = 0; i < count; i++)
        {
            ticks[i] = i * step;
        }

        return (max, ticks);
    }

    private void DrawEmpty(IChartSurface surface, double width, double height)
    {
        var text = Label(EmptyLabel, 13d, SecondaryTextBrush);
        surface.DrawText(text, new Point((width - text.Width) / 2d, (height - text.Height) / 2d));
    }

    private void DrawLegend(IChartSurface surface, PoolPlotData data, double width)
    {
        var centerY = _legendTop + _legendHeight / 2d;
        var x = PadX;
        var limit = width - PadX;

        foreach (var group in data.Groups)
        {
            var color = PoolChartDefaults.SeriesColor(Palette, group.ColorIndex);
            var label = Label($"{group.Name} (n={group.Count})", 12.5d, TextBrush, FontWeight.Medium);
            var itemWidth = 19d + label.Width;
            if (x + itemWidth > limit)
            {
                break;
            }

            surface.DrawRectangle(
                new ImmutableSolidColorBrush(color),
                null,
                new RoundedRect(new Rect(x, centerY - 5.5d, 12d, 11d), 3.5d));
            surface.DrawText(label, new Point(x + 19d, centerY - label.Height / 2d));
            x += itemWidth + 16d;
        }

        // Status key: solid pill = event, light pill with arrow = censored.
        var keyX = x + 2d;
        if (keyX + 164d > limit)
        {
            return;
        }

        surface.DrawLine(new Pen(AxisBrush, 1d), new Point(keyX, centerY - 8d), new Point(keyX, centerY + 8d));
        var cursor = keyX + 14d;

        var eventBrush = new ImmutableSolidColorBrush(PoolChartDefaults.EventKeyColor);
        surface.DrawRectangle(eventBrush, null, new RoundedRect(new Rect(cursor, centerY - 4d, 18d, 8d), 4d));
        var eventLabel = Label("事件", 12d, SecondaryTextBrush);
        surface.DrawText(eventLabel, new Point(cursor + 24d, centerY - eventLabel.Height / 2d));
        cursor += 24d + eventLabel.Width + 18d;

        var censoredColor = PoolChartDefaults.CensoredKeyColor;
        surface.DrawRectangle(
            new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(censoredColor, 0.18d)),
            new ImmutablePen(new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(censoredColor, 0.9d)), 1.2d),
            new RoundedRect(new Rect(cursor, centerY - 4d, 18d, 8d), 4d));
        DrawCensorArrow(surface, cursor + 20d, centerY, censoredColor, 1d);
        var censoredLabel = Label("删失", 12d, SecondaryTextBrush);
        surface.DrawText(censoredLabel, new Point(cursor + 34d, centerY - censoredLabel.Height / 2d));

        // Response marker key: one shape per OVRLRESP category present on the bars.
        if (!data.HasMarkers)
        {
            return;
        }

        var markerX = cursor + 34d + censoredLabel.Width + 14d;
        if (markerX + 12d > limit)
        {
            return;
        }

        surface.DrawLine(new Pen(AxisBrush, 1d), new Point(markerX, centerY - 8d), new Point(markerX, centerY + 8d));
        markerX += 12d;

        var caption = Label("缓解评估", 12d, SecondaryTextBrush);
        if (markerX + caption.Width > limit)
        {
            return;
        }

        surface.DrawText(caption, new Point(markerX, centerY - caption.Height / 2d));
        markerX += caption.Width + 10d;

        foreach (var category in data.MarkerCategories)
        {
            var code = PoolChartDefaults.ResponseCode(category);
            var count = data.CountMarkers(category);
            var label = Label($"{code} {count}", 12d, SecondaryTextBrush);
            const double iconWidth = 12d;
            var itemWidth = iconWidth + 5d + label.Width;
            if (markerX + itemWidth > limit)
            {
                break;
            }

            DrawMarkerShape(
                surface,
                new Point(markerX + iconWidth / 2d, centerY),
                4.1d,
                category,
                PoolChartDefaults.ResponseColor(category),
                1.1d);
            surface.DrawText(label, new Point(markerX + iconWidth + 5d, centerY - label.Height / 2d));
            markerX += itemWidth + 12d;
        }
    }

    private void DrawLanes(IChartSurface surface, PoolPlotData data, IInteractiveSurface? interactive = null)
    {
        var plotWidth = _plotRight - _plotLeft;
        var gridPen = new Pen(GridBrush, 1d);
        var lanePen = new Pen(LaneBrush, 1d);
        var axisPen = new Pen(AxisBrush, 1d);

        foreach (var tick in _ticks)
        {
            if (tick <= 0d)
            {
                continue;
            }

            var x = _plotLeft + tick / _xMax * plotWidth;
            if (x <= _plotRight + 0.5d)
            {
                surface.DrawLine(gridPen, new Point(x, _plotTop), new Point(x, _plotBottom));
            }
        }

        for (var i = 1; i < data.Subjects.Count; i++)
        {
            var y = _contentTop + i * _rowHeight;
            surface.DrawLine(lanePen, new Point(_plotLeft, y), new Point(_plotRight, y));
        }

        if (interactive is not null)
        {
            for (var i = 0; i < data.Subjects.Count; i++)
            {
                var top = _contentTop + i * _rowHeight;
                var band = new Rect(_plotLeft - 6d, top + 1.5d, plotWidth + 12d, Math.Max(2d, _rowHeight - 3d));
                using (interactive.PushAttributeGroup($"class=\"sf-band\" data-sf-row=\"{i}\" display=\"none\""))
                {
                    surface.DrawRectangle(HoverBandBrush, null, new RoundedRect(band, 8d));
                }
            }
        }

        if (_hoverIndex >= 0 && _hoverIndex < data.Subjects.Count)
        {
            var top = _contentTop + _hoverIndex * _rowHeight;
            var band = new Rect(_plotLeft - 6d, top + 1.5d, plotWidth + 12d, Math.Max(2d, _rowHeight - 3d));
            surface.DrawRectangle(HoverBandBrush, null, new RoundedRect(band, 8d));
        }

        surface.DrawLine(axisPen, new Point(_plotLeft, _plotTop), new Point(_plotLeft, _plotBottom));
        surface.DrawLine(axisPen, new Point(_plotLeft, _plotBottom), new Point(_plotRight, _plotBottom));
    }

    private void DrawBarsAndLabels(
        IChartSurface surface,
        PoolPlotData data,
        bool export,
        IInteractiveSurface? interactive = null)
    {
        var subjects = data.Subjects;
        var count = subjects.Count;
        var plotWidth = _plotRight - _plotLeft;
        var reveal = Math.Clamp(CurrentReveal, 0d, 1d);
        var labelStep = _rowHeight < 14d ? (int)Math.Ceiling(14d / _rowHeight) : 1;
        var showValues = ShowValues && _rowHeight >= 19d;

        for (var i = 0; i < count; i++)
        {
            var subject = subjects[i];
            var centerY = _contentTop + (i + 0.5d) * _rowHeight;
            var groupColor = PoolChartDefaults.SeriesColor(Palette, subject.GroupIndex);
            var delay = count > 1 ? (double)i / (count - 1) * RowStagger : 0d;
            var progress = EaseOut(Math.Clamp(reveal * (1d + RowStagger) - delay, 0d, 1d));
            var fullWidth = subject.Duration / _xMax * plotWidth;
            var barWidth = Math.Max(0d, fullWidth * progress);
            var hovered = i == _hoverIndex;
            var dimmed = _hoverIndex >= 0 && !hovered;

            if (labelStep == 1 || i % labelStep == 0)
            {
                if (interactive is not null)
                {
                    var idleLabel = Label(subject.SubjectId, 12d, SecondaryTextBrush);
                    interactive.DrawText(
                        idleLabel,
                        new Point(_plotLeft - 12d - idleLabel.Width, centerY - idleLabel.Height / 2d),
                        $"class=\"sf-lid\" data-sf-row=\"{i}\"");
                    var hoverLabel = Label(subject.SubjectId, 12d, TextBrush, FontWeight.SemiBold);
                    interactive.DrawText(
                        hoverLabel,
                        new Point(_plotLeft - 12d - hoverLabel.Width, centerY - hoverLabel.Height / 2d),
                        $"class=\"sf-lhv\" data-sf-row=\"{i}\" display=\"none\"");
                }
                else
                {
                    var labelBrush = hovered ? TextBrush : SecondaryTextBrush;
                    var label = Label(subject.SubjectId, 12d, labelBrush, hovered ? FontWeight.SemiBold : FontWeight.Normal);
                    surface.DrawText(label, new Point(_plotLeft - 12d - label.Width, centerY - label.Height / 2d));
                }
            }

            using (interactive is not null
                       ? interactive.PushAttributeGroup($"class=\"sf-body\" data-sf-row=\"{i}\" opacity=\"1\"")
                       : surface.PushOpacity(dimmed ? 0.42d : 1d))
            {
                if (barWidth > 0.5d)
                {
                    // Small corner radius instead of a full pill so bars read as rounded columns.
                    var radius = Math.Min(4d, _barThickness / 2d);
                    var rect = new Rect(_plotLeft, centerY - _barThickness / 2d, barWidth, _barThickness);
                    if (subject.IsCensored)
                    {
                        var fill = new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(groupColor, 0.18d));
                        var stroke = new ImmutablePen(new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(groupColor, 0.9d)), 1.4d);
                        surface.DrawRectangle(fill, stroke, new RoundedRect(rect, radius));
                        if (progress > 0.25d)
                        {
                            DrawCensorArrow(surface, _plotLeft + barWidth + 2d, centerY, groupColor, progress);
                        }
                    }
                    else
                    {
                        surface.DrawRectangle(new ImmutableSolidColorBrush(groupColor), null, new RoundedRect(rect, radius));
                    }
                }

                if (barWidth > 0.5d && subject.Markers.Count > 0)
                {
                    DrawMarkers(surface, subject, i, centerY, barWidth, export, interactive);
                }
            }

            if (showValues && progress > 0.55d)
            {
                var value = subject.Duration.ToString("0.0", CultureInfo.InvariantCulture);
                var endX = _plotLeft + barWidth;
                if (interactive is not null)
                {
                    var idleText = Label(value, 11.5d, SecondaryTextBrush);
                    EmitExportValueLabel(interactive, subject, groupColor, i, centerY, endX, idleText, "sf-vid", hidden: false);
                    var hoverText = Label(value, 11.5d, TextBrush, FontWeight.SemiBold);
                    EmitExportValueLabel(interactive, subject, groupColor, i, centerY, endX, hoverText, "sf-vhv", hidden: true);
                }
                else
                {
                    var valueBrush = hovered ? TextBrush : SecondaryTextBrush;
                    var valueWeight = hovered ? FontWeight.SemiBold : FontWeight.Normal;
                    var valueText = Label(value, 11.5d, valueBrush, valueWeight);
                    var labelX = endX + (subject.IsCensored ? 14d : 8d);

                    if (labelX + valueText.Width <= _plotRight + 2d)
                    {
                        surface.DrawText(valueText, new Point(labelX, centerY - valueText.Height / 2d));
                    }
                    else
                    {
                        var insideX = endX - 8d - valueText.Width;
                        if (insideX > _plotLeft + 4d)
                        {
                            var insideBrush = subject.IsCensored ? (IBrush)new ImmutableSolidColorBrush(groupColor) : Brushes.White;
                            var inside = Label(value, 11.5d, insideBrush, FontWeight.SemiBold);
                            surface.DrawText(inside, new Point(insideX, centerY - inside.Height / 2d));
                        }
                    }
                }
            }
        }
    }

    /// <summary>Emits an idle or hover value label for the interactive export, using the same outside/inside placement rules as the live chart.</summary>
    private void EmitExportValueLabel(
        IInteractiveSurface interactive,
        PoolPlotSubject subject,
        Color groupColor,
        int rowIndex,
        double centerY,
        double endX,
        ChartText text,
        string className,
        bool hidden)
    {
        var labelX = endX + (subject.IsCensored ? 14d : 8d);
        var display = hidden ? " display=\"none\"" : string.Empty;
        if (labelX + text.Width <= _plotRight + 2d)
        {
            interactive.DrawText(
                text,
                new Point(labelX, centerY - text.Height / 2d),
                $"class=\"{className}\" data-sf-row=\"{rowIndex}\"{display}");
            return;
        }

        var insideX = endX - 8d - text.Width;
        if (insideX > _plotLeft + 4d)
        {
            var insideBrush = subject.IsCensored ? (IBrush)new ImmutableSolidColorBrush(groupColor) : Brushes.White;
            var inside = Label(text.Text, 11.5d, insideBrush, FontWeight.SemiBold);
            interactive.DrawText(
                inside,
                new Point(insideX, centerY - inside.Height / 2d),
                $"class=\"{className}\" data-sf-row=\"{rowIndex}\"{display}");
        }
    }

    /// <summary>Draws the OVRLRESP markers that the reveal animation has already uncovered on one bar.</summary>
    private void DrawMarkers(
        IChartSurface surface,
        PoolPlotSubject subject,
        int subjectIndex,
        double centerY,
        double barWidth,
        bool export,
        IInteractiveSurface? interactive = null)
    {
        var plotWidth = _plotRight - _plotLeft;
        var radius = Math.Clamp(_barThickness * 0.27d, 3.2d, 4.8d);
        for (var markerIndex = 0; markerIndex < subject.Markers.Count; markerIndex++)
        {
            var marker = subject.Markers[markerIndex];
            var fullX = marker.Time / _xMax * plotWidth;
            if (fullX > barWidth + 0.5d)
            {
                continue;
            }

            var x = _plotLeft + fullX;
            var color = PoolChartDefaults.ResponseColor(marker.Category);
            if (interactive is not null)
            {
                using (interactive.PushAttributeGroup($"class=\"sf-marker\" data-sf-row=\"{subjectIndex}\" data-sf-marker=\"{markerIndex}\""))
                {
                    using (interactive.PushAttributeGroup("class=\"sf-m-idle\""))
                    {
                        DrawMarkerShape(surface, new Point(x, centerY), radius, marker.Category, color, 1.25d);
                    }

                    var hoverRadius = radius * 1.3d;
                    using (interactive.PushAttributeGroup("class=\"sf-m-hov\" display=\"none\""))
                    {
                        surface.DrawEllipse(
                            new ImmutableSolidColorBrush(Colors.White),
                            new ImmutablePen(new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.45d)), 1.2d),
                            new Point(x, centerY),
                            hoverRadius + 2.4d,
                            hoverRadius + 2.4d);
                        DrawMarkerShape(surface, new Point(x, centerY), hoverRadius, marker.Category, color, 1.25d);
                    }
                }

                _exportMarkerHits.Add(new ExportMarkerHit(subjectIndex, markerIndex, x, centerY, radius));
                continue;
            }

            var hovered = _hoverMarkerSubject == subjectIndex && ReferenceEquals(_hoverMarker, marker);
            var r = hovered ? radius * 1.3d : radius;
            if (hovered)
            {
                surface.DrawEllipse(
                    new ImmutableSolidColorBrush(Colors.White),
                    new ImmutablePen(new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.45d)), 1.2d),
                    new Point(x, centerY),
                    r + 2.4d,
                    r + 2.4d);
            }

            DrawMarkerShape(surface, new Point(x, centerY), r, marker.Category, color, 1.25d);
            if (!export)
            {
                _markerHits.Add(new MarkerHit(x, centerY, r, subjectIndex, marker));
            }
        }
    }

    /// <summary>Draws one response marker shape: CR circle, PR diamond, SD square, PD triangle, NE small circle.</summary>
    private static void DrawMarkerShape(
        IChartSurface surface,
        Point center,
        double radius,
        ResponseCategory category,
        Color color,
        double strokeThickness)
    {
        var fill = new ImmutableSolidColorBrush(color);
        var stroke = new ImmutablePen(new ImmutableSolidColorBrush(Colors.White), strokeThickness);
        switch (category)
        {
            case ResponseCategory.CompleteResponse:
                surface.DrawEllipse(fill, stroke, center, radius * 0.92d, radius * 0.92d);
                return;

            case ResponseCategory.StableDisease:
                var half = radius * 0.82d;
                surface.DrawRectangle(fill, stroke, new RoundedRect(new Rect(center.X - half, center.Y - half, half * 2d, half * 2d), 1.2d));
                return;

            case ResponseCategory.ProgressiveDisease:
                var triangle = new ChartPath()
                    .MoveTo(new Point(center.X, center.Y - radius * 1.04d))
                    .LineTo(new Point(center.X + radius, center.Y + radius * 0.82d))
                    .LineTo(new Point(center.X - radius, center.Y + radius * 0.82d))
                    .Close();
                surface.DrawPath(triangle, fill, stroke);
                return;

            case ResponseCategory.PartialResponse:
                var diamond = new ChartPath()
                    .MoveTo(new Point(center.X, center.Y - radius * 1.08d))
                    .LineTo(new Point(center.X + radius * 1.08d, center.Y))
                    .LineTo(new Point(center.X, center.Y + radius * 1.08d))
                    .LineTo(new Point(center.X - radius * 1.08d, center.Y))
                    .Close();
                surface.DrawPath(diamond, fill, stroke);
                return;

            default:
                surface.DrawEllipse(fill, stroke, center, radius * 0.66d, radius * 0.66d);
                return;
        }
    }

    private void DrawAxis(IChartSurface surface, PoolPlotData data)
    {
        var plotWidth = _plotRight - _plotLeft;
        var axisPen = new Pen(AxisBrush, 1d);
        var step = _ticks.Length > 1 ? _ticks[1] - _ticks[0] : 1d;
        var tickFormat = step == Math.Floor(step) ? "0" : step < 1d ? "0.0" : "0.#";

        foreach (var tick in _ticks)
        {
            var x = _plotLeft + tick / _xMax * plotWidth;
            if (x > _plotRight + 0.5d)
            {
                continue;
            }

            surface.DrawLine(axisPen, new Point(x, _plotBottom), new Point(x, _plotBottom + 4d));
            var label = Label(tick.ToString(tickFormat, CultureInfo.InvariantCulture), 11.5d, SecondaryTextBrush);
            surface.DrawText(label, new Point(x - label.Width / 2d, _plotBottom + 7d));
        }

        var title = data.ValueAxisTitle;
        if (!string.IsNullOrEmpty(title))
        {
            var titleText = Label(title, 12d, SecondaryTextBrush);
            surface.DrawText(titleText, new Point((_plotLeft + _plotRight) / 2d - titleText.Width / 2d, _plotBottom + 28d));
        }
    }

    private static void DrawCensorArrow(IChartSurface surface, double startX, double centerY, Color color, double scale)
    {
        var factor = Math.Clamp(scale, 0d, 1d);
        var half = 4.5d * factor;
        var length = 8d * factor;
        if (length < 0.5d)
        {
            return;
        }

        var arrow = new ChartPath()
            .MoveTo(new Point(startX, centerY - half))
            .LineTo(new Point(startX + length, centerY))
            .LineTo(new Point(startX, centerY + half))
            .Close();
        surface.DrawPath(arrow, new ImmutableSolidColorBrush(color), null);
    }

    private static double EaseOut(double t) => 1d - Math.Pow(1d - t, 3d);

    /// <summary>Measured text for the chart renderer (works on screen and in SVG export).</summary>
    private ChartText Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal)
        => ChartTextFactory.Create(TextElement.GetFontFamily(this), text, size, brush, weight);
}
