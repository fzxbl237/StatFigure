using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Waterfall;

namespace StatFigure.Charts;

/// <summary>Layout and painting of <see cref="WaterfallChart"/>.</summary>
public sealed partial class WaterfallChart
{
    private const double PadX = 14d;
    private const double PadTop = 10d;
    private const double PadBottom = 8d;
    private const double BarStagger = 0.55d;
    private const double BottomArea = 52d;

    private static readonly Color s_zeroLineColor = Color.Parse("#94A3B8");
    private static readonly string s_yAxisTitle = "相对基线变化（%）";
    private static readonly string s_xAxisTitle = "受试者（按最佳变化百分比降序）";

    private double _plotLeft;
    private double _plotTop;
    private double _plotRight;
    private double _plotBottom;
    private double _legendTop;
    private double _legendHeight;
    private double _slotWidth;
    private double _barWidth;
    private double _yMin;
    private double _yMax = 1d;
    private double[] _yTicks = [0d, 1d];
    private int _labelStep = 1;
    private bool _valueLabelFits;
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
            _slotWidth = 0d;
            DrawEmpty(new AvaloniaChartSurface(context), width, height);
            return;
        }

        RenderChart(new AvaloniaChartSurface(context), data, width, height, export: false);
    }

    /// <summary>Paints the chart into any <see cref="IChartSurface"/>; export mode skips hover overlays.</summary>
    private void RenderChart(IChartSurface surface, WaterfallPlotData data, double width, double height, bool export)
    {
        ComputeLayout(data, width, height);

        if (IsLegendVisible)
        {
            DrawLegend(surface, data, width);
        }

        DrawBackground(surface);
        if (!export)
        {
            DrawHoverBand(surface, data);
        }

        DrawThresholdLines(surface);
        DrawBarsAndLabels(surface, data);
        DrawThresholdPills(surface);
        DrawYAxis(surface);
        DrawXAxisTitle(surface);

        if (!export && _hoverIndex >= 0 && _hoverIndex < data.Subjects.Count)
        {
            DrawSubjectLabel(surface, data, _hoverIndex, hovered: true);
        }
    }

    private void ComputeLayout(WaterfallPlotData data, double width, double height)
    {
        var count = data.Subjects.Count;
        _legendTop = PadTop;
        _legendHeight = IsLegendVisible ? 28d : 0d;
        var legendGap = IsLegendVisible ? 6d : 0d;

        (_yMin, _yMax, _yTicks) = BuildScale(data.MinPercentChange, data.MaxPercentChange, ShowThresholds);

        var widestTick = 0d;
        foreach (var tick in _yTicks)
        {
            widestTick = Math.Max(widestTick, Label(WaterfallPlotData.FormatTickPercent(tick), 11.5d, SecondaryTextBrush).Width);
        }

        var gutter = Math.Clamp(widestTick + 34d, 62d, 130d);
        _plotLeft = PadX + gutter;
        _plotRight = Math.Max(_plotLeft + 80d, width - PadX - 14d);
        _plotTop = PadTop + _legendHeight + legendGap;
        _plotBottom = Math.Max(_plotTop + 100d, height - PadBottom - BottomArea);

        _slotWidth = (_plotRight - _plotLeft) / count;
        _barWidth = Math.Clamp(_slotWidth * 0.56d, 4d, 38d);

        var widestValue = 0d;
        var widestSubject = 0d;
        foreach (var subject in data.Subjects)
        {
            widestValue = Math.Max(
                widestValue,
                Label(WaterfallPlotData.FormatPercentCompact(subject.PercentChange), 11.5d, TextBrush, FontWeight.SemiBold).Width);
            widestSubject = Math.Max(widestSubject, Label(subject.SubjectId, 11.5d, SecondaryTextBrush).Width);
        }

        _valueLabelFits = widestValue <= Math.Max(0d, _slotWidth - 4d);
        _labelStep = Math.Max(1, (int)Math.Ceiling((widestSubject + 6d) / Math.Max(1d, _slotWidth)));
    }

    /// <summary>Picks a readable percent axis that always contains 0 and, when shown, the RECIST thresholds.</summary>
    internal static (double Min, double Max, double[] Ticks) BuildScale(double minValue, double maxValue, bool includeThresholds)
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
        if (includeThresholds)
        {
            low = Math.Min(low, WaterfallThresholds.PartialResponsePercent);
            high = Math.Max(high, WaterfallThresholds.ProgressiveDiseasePercent);
        }

        var span = high - low;
        if (span < 1e-6d)
        {
            low -= 25d;
            high += 25d;
            span = high - low;
        }

        var paddedLow = low - span * 0.12d;
        var paddedHigh = high + span * 0.12d;
        var targetSpan = paddedHigh - paddedLow;
        double[] steps = [1d, 2d, 2.5d, 5d, 10d, 20d, 25d, 50d, 100d, 200d, 250d, 500d, 1000d];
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

        var min = Math.Floor(paddedLow / step + 1e-9d) * step;
        var max = Math.Ceiling(paddedHigh / step - 1e-9d) * step;
        if (max <= high)
        {
            max += step;
        }

        if (min >= low)
        {
            min -= step;
        }

        var count = (int)Math.Round((max - min) / step) + 1;
        var ticks = new double[count];
        for (var i = 0; i < count; i++)
        {
            ticks[i] = min + i * step;
        }

        return (min, max, ticks);
    }

    private double Y(double value) => _plotBottom - (value - _yMin) / (_yMax - _yMin) * (_plotBottom - _plotTop);

    private void DrawEmpty(IChartSurface surface, double width, double height)
    {
        var text = Label(EmptyLabel, 13d, SecondaryTextBrush);
        surface.DrawText(text, new Point((width - text.Width) / 2d, (height - text.Height) / 2d));
    }

    private void DrawLegend(IChartSurface surface, WaterfallPlotData data, double width)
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

        var formatted = WaterfallPlotData.FormatTickPercent(value);
        var text = Label(value > 0d ? $"+{formatted}" : formatted, 10.5d, new ImmutableSolidColorBrush(color), FontWeight.SemiBold);
        var width = text.Width + 14d;
        var height = 18d;
        var x = _plotRight - width - 4d;
        var top = Math.Clamp(y - height / 2d, _plotTop + 1d, Math.Max(_plotTop + 1d, _plotBottom - height - 1d));
        var fill = new ImmutableSolidColorBrush(Colors.White);
        var pen = new ImmutablePen(new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.5d)), 1d);
        surface.DrawRectangle(fill, pen, new RoundedRect(new Rect(x, top, width, height), height / 2d));
        surface.DrawText(text, new Point(x + (width - text.Width) / 2d, top + (height - text.Height) / 2d));
    }

    private void DrawHoverBand(IChartSurface surface, WaterfallPlotData data)
    {
        if (_hoverIndex < 0 || _hoverIndex >= data.Subjects.Count)
        {
            return;
        }

        var band = new Rect(
            _plotLeft + _hoverIndex * _slotWidth + 1.5d,
            _plotTop,
            Math.Max(2d, _slotWidth - 3d),
            _plotBottom - _plotTop);
        surface.DrawRectangle(HoverBandBrush, null, new RoundedRect(band, 8d));
    }

    private void DrawBarsAndLabels(IChartSurface surface, WaterfallPlotData data)
    {
        var subjects = data.Subjects;
        var count = subjects.Count;
        var reveal = Math.Clamp(CurrentReveal, 0d, 1d);
        var yZero = Y(0d);

        for (var i = 0; i < count; i++)
        {
            var subject = subjects[i];
            var centerX = _plotLeft + (i + 0.5d) * _slotWidth;
            var delay = count > 1 ? (double)i / (count - 1) * BarStagger : 0d;
            var progress = EaseOut(Math.Clamp(reveal * (1d + BarStagger) - delay, 0d, 1d));
            var yEnd = Y(subject.PercentChange);
            var fullHeight = Math.Abs(yEnd - yZero);
            var height = fullHeight * progress;
            var hovered = i == _hoverIndex;
            var dimmed = _hoverIndex >= 0 && !hovered;

            using (surface.PushOpacity(dimmed ? 0.42d : 1d))
            {
                if (height > 0.4d)
                {
                    var top = subject.PercentChange >= 0d ? yZero - height : yZero;
                    var rect = new Rect(centerX - _barWidth / 2d, top, _barWidth, height);
                    var radius = Math.Min(4d, Math.Min(_barWidth / 2d, height / 2d));
                    surface.DrawRectangle(
                        new ImmutableSolidColorBrush(PoolChartDefaults.ResponseColor(subject.Category)),
                        null,
                        new RoundedRect(rect, radius));
                }
            }

            if (ShowValues && _valueLabelFits && progress > 0.55d)
            {
                var valueBrush = hovered ? TextBrush : SecondaryTextBrush;
                var valueWeight = hovered ? FontWeight.SemiBold : FontWeight.Normal;
                var valueText = Label(WaterfallPlotData.FormatPercentCompact(subject.PercentChange), 11.5d, valueBrush, valueWeight);
                var labelX = Math.Clamp(centerX - valueText.Width / 2d, _plotLeft, Math.Max(_plotLeft, _plotRight - valueText.Width));
                var labelY = subject.PercentChange >= 0d
                    ? Math.Max(_plotTop, yZero - height - valueText.Height - 2d)
                    : Math.Min(_plotBottom - valueText.Height, yZero + height + 2d);
                surface.DrawText(valueText, new Point(labelX, labelY));
            }
        }

        for (var i = 0; i < count; i++)
        {
            if (i == _hoverIndex)
            {
                continue;
            }

            if (_labelStep == 1 || i % _labelStep == 0)
            {
                DrawSubjectLabel(surface, data, i, hovered: false);
            }
        }
    }

    private void DrawSubjectLabel(IChartSurface surface, WaterfallPlotData data, int index, bool hovered)
    {
        if (index < 0 || index >= data.Subjects.Count)
        {
            return;
        }

        var centerX = _plotLeft + (index + 0.5d) * _slotWidth;
        var label = Label(
            data.Subjects[index].SubjectId,
            11.5d,
            hovered ? TextBrush : SecondaryTextBrush,
            hovered ? FontWeight.SemiBold : FontWeight.Normal);
        var labelX = Math.Clamp(centerX - label.Width / 2d, PadX, Math.Max(PadX, _plotRight - label.Width));
        surface.DrawText(label, new Point(labelX, _plotBottom + 8d));
    }

    private void DrawYAxis(IChartSurface surface)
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
                WaterfallPlotData.FormatTickPercent(tick),
                11.5d,
                isZero ? TextBrush : SecondaryTextBrush,
                isZero ? FontWeight.SemiBold : FontWeight.Normal);
            surface.DrawText(label, new Point(_plotLeft - 8d - label.Width, y - label.Height / 2d));
        }

        // Rotated y-axis title in the far-left padding.
        var title = Label(s_yAxisTitle, 11.5d, SecondaryTextBrush);
        var centerX = PadX + 4d;
        var centerY = _plotTop + (_plotBottom - _plotTop) / 2d;
        using (surface.PushTransform(Matrix.CreateRotation(-Math.PI / 2d) * Matrix.CreateTranslation(centerX - title.Height / 2d, centerY + title.Width / 2d)))
        {
            surface.DrawText(title, new Point(0d, 0d));
        }
    }

    private void DrawXAxisTitle(IChartSurface surface)
    {
        var title = Label(s_xAxisTitle, 12d, SecondaryTextBrush);
        surface.DrawText(title, new Point((_plotLeft + _plotRight) / 2d - title.Width / 2d, _plotBottom + 30d));
    }

    private static double EaseOut(double t) => 1d - Math.Pow(1d - t, 3d);

    /// <summary>Measured text for the chart renderer (works on screen and in SVG export).</summary>
    private ChartText Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal)
        => ChartTextFactory.Create(TextElement.GetFontFamily(this), text, size, brush, weight);
}
