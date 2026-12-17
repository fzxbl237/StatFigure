using System.Globalization;
using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Forest;

namespace StatFigure.Charts;

/// <summary>Layout and painting of <see cref="ForestChart"/>.</summary>
public sealed partial class ForestChart
{
    private const double PadX = 14d;
    private const double PadTop = 6d;
    private const double PadBottom = 10d;
    private const double ColumnHeaderHeight = 42d;
    private const double EventColumnWidth = 78d;
    private const double LabelIndent = 14d;
    private const double MinPlotWidth = 150d;
    private const double AxisReserve = 46d;

    private static readonly Color s_accent = Color.Parse("#DB2777");
    private static readonly Color s_invalidLineColor = Color.Parse("#94A3B8");

    private static readonly double[] s_tickCandidates =
    [
        0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5,
        1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000,
    ];

    private readonly List<RowLayout> _rowLayouts = [];
    private double _labelLeft;
    private double _labelWidth;
    private double _expCenter;
    private double _refCenter;
    private double _plotLeft;
    private double _plotRight;
    private double _ratioLeft;
    private double _rowsTop;
    private double _axisY;
    private double _logMin;
    private double _logMax = 1d;
    private double[] _xTicks = [1d];
    private double _maxWeight = 1d;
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
        if (data is null || data.Rows.Count == 0)
        {
            DrawEmpty(new AvaloniaChartSurface(context), width, height);
            return;
        }

        RenderChart(new AvaloniaChartSurface(context), data, width, height, export: false);
    }

    /// <summary>Paints the chart into any <see cref="IChartSurface"/>; export mode skips hover overlays.</summary>
    private void RenderChart(IChartSurface surface, ForestPlotData data, double width, double height, bool export)
    {
        ComputeLayout(data, width, height);

        DrawRowBands(surface, width, export);
        DrawGridAndReferenceLine(surface);
        DrawAxis(surface, width, height);
        DrawColumnHeader(surface, width);
        DrawRows(surface, data, width, export);
    }

    private void ComputeLayout(ForestPlotData data, double width, double height)
    {
        var innerLeft = PadX;
        var innerRight = Math.Max(PadX + 120d, width - PadX);
        var innerWidth = innerRight - innerLeft;

        var ratioHeader = Label("HR (95% CI)", 11d, SecondaryTextBrush, FontWeight.SemiBold);
        var widestRatio = ratioHeader.Width;
        foreach (var row in data.Rows)
        {
            if (row.IsHeader)
            {
                continue;
            }

            var ratioText = Label(
                ForestPlotData.FormatHazardRatioCi(row),
                12d,
                TextBrush,
                row.IsOverall ? FontWeight.SemiBold : FontWeight.Normal);
            widestRatio = Math.Max(widestRatio, ratioText.Width);
        }

        var ratioWidth = Math.Clamp(widestRatio + 8d, 96d, 168d);
        _ratioLeft = innerRight - ratioWidth;

        var widestLabel = Label("亚组", 11d, SecondaryTextBrush, FontWeight.SemiBold).Width;
        foreach (var row in data.Rows)
        {
            var size = row.IsOverall ? 13d : row.IsHeader ? 12d : 12.5d;
            var indent = row.IsHeader || row.IsOverall || row.Dimension is null ? 0d : LabelIndent;
            var measured = Label(row.Label, size, TextBrush).Width + indent;
            widestLabel = Math.Max(widestLabel, measured);
        }

        _labelLeft = innerLeft;
        var maxLabel = innerWidth - EventColumnWidth * 2d - ratioWidth - MinPlotWidth - 36d;
        var cap = Math.Max(96d, Math.Min(250d, maxLabel));
        _labelWidth = Math.Clamp(widestLabel + 12d, 96d, cap);

        _expCenter = _labelLeft + _labelWidth + EventColumnWidth / 2d;
        _refCenter = _labelLeft + _labelWidth + EventColumnWidth * 1.5d;
        _plotLeft = _labelLeft + _labelWidth + EventColumnWidth * 2d + 10d;
        _plotRight = Math.Max(_plotLeft + 60d, _ratioLeft - 12d);

        (_logMin, _logMax, _xTicks) = BuildLogScale(data);

        _rowLayouts.Clear();
        _rowsTop = PadTop + ColumnHeaderHeight;
        var available = Math.Max(40d, height - PadBottom - AxisReserve - _rowsTop);
        double dataUnits = 0d;
        double headerUnits = 0d;
        foreach (var row in data.Rows)
        {
            if (row.IsHeader)
            {
                headerUnits += 0.84d;
            }
            else
            {
                dataUnits += 1d;
            }
        }

        var dataHeight = Math.Clamp(available / Math.Max(1d, dataUnits + headerUnits), 20d, 36d);
        var headerHeight = dataHeight * 0.84d;
        var y = _rowsTop;
        var dimensionIndex = 0;
        double maxWeight = 0d;
        for (var i = 0; i < data.Rows.Count; i++)
        {
            var row = data.Rows[i];
            double rowHeight;
            string? dimension;
            double? interactionP;
            if (row.IsHeader)
            {
                rowHeight = headerHeight;
                dimension = row.Label;
                interactionP = dimensionIndex < data.Dimensions.Count
                    ? data.Dimensions[dimensionIndex].InteractionP
                    : null;
                dimensionIndex++;
            }
            else
            {
                rowHeight = dataHeight;
                dimension = row.Dimension;
                interactionP = row.InteractionP;
                if (row.IsEstimable && row.Weight > maxWeight)
                {
                    maxWeight = row.Weight;
                }
            }

            _rowLayouts.Add(new RowLayout(i, row, y, rowHeight, dimension, interactionP, row.IsHeader));
            y += rowHeight;
        }

        _maxWeight = maxWeight > 0d ? maxWeight : 1d;
        _axisY = Math.Min(height - 28d, y + 10d);
    }

    /// <summary>Builds a base-10 log axis that always includes the hazard-ratio-of-1 reference line.</summary>
    internal static (double LogMin, double LogMax, double[] Ticks) BuildLogScale(double minLimit, double maxLimit)
    {
        if (!double.IsFinite(minLimit) || minLimit <= 0d)
        {
            minLimit = 0.2d;
        }

        if (!double.IsFinite(maxLimit) || maxLimit <= 0d)
        {
            maxLimit = 5d;
        }

        minLimit = Math.Min(minLimit, 1d);
        maxLimit = Math.Max(maxLimit, 1d);
        var logMin = Math.Log10(minLimit);
        var logMax = Math.Log10(maxLimit);
        if (logMax - logMin < 0.5d)
        {
            var mid = (logMin + logMax) / 2d;
            logMin = mid - 0.35d;
            logMax = mid + 0.35d;
        }

        var pad = Math.Max((logMax - logMin) * 0.06d, 0.04d);
        logMin -= pad;
        logMax += pad;

        var ticks = new List<double>();
        foreach (var candidate in s_tickCandidates)
        {
            var logTick = Math.Log10(candidate);
            if (logTick >= logMin && logTick <= logMax)
            {
                ticks.Add(candidate);
            }
        }

        if (ticks.Count < 2)
        {
            ticks.Clear();
            ticks.Add(Math.Pow(10d, logMin));
            ticks.Add(1d);
            ticks.Add(Math.Pow(10d, logMax));
        }

        return (logMin, logMax, ticks.ToArray());
    }

    private static (double LogMin, double LogMax, double[] Ticks) BuildLogScale(ForestPlotData data)
    {
        var min = double.PositiveInfinity;
        var max = double.NegativeInfinity;
        foreach (var row in data.Rows)
        {
            if (row.IsHeader || !row.IsEstimable)
            {
                continue;
            }

            if (row.LowerLimit is { } lower && lower > 0d && double.IsFinite(lower))
            {
                min = Math.Min(min, lower);
            }

            if (row.UpperLimit is { } upper && upper > 0d && double.IsFinite(upper))
            {
                max = Math.Max(max, upper);
            }
        }

        return BuildLogScale(min, max);
    }

    private double X(double hazardRatio)
        => _plotLeft + (Math.Log10(hazardRatio) - _logMin) / (_logMax - _logMin) * (_plotRight - _plotLeft);

    private void DrawEmpty(IChartSurface surface, double width, double height)
    {
        var text = Label(EmptyLabel, 13d, SecondaryTextBrush);
        surface.DrawText(text, new Point((width - text.Width) / 2d, (height - text.Height) / 2d));
    }

    private void DrawRowBands(IChartSurface surface, double width, bool export)
    {
        var bandWidth = Math.Max(0d, width - PadX * 2d);
        foreach (var layout in _rowLayouts)
        {
            if (layout.IsDimensionHeader)
            {
                surface.DrawRectangle(
                    PoolChartDefaults.Lane,
                    null,
                    new RoundedRect(new Rect(PadX, layout.Top + 2d, bandWidth, Math.Max(1d, layout.Height - 4d)), 6d));
            }
            else if (!export && layout.Index == _hoverRow)
            {
                surface.DrawRectangle(
                    PoolChartDefaults.HoverBand,
                    null,
                    new RoundedRect(new Rect(PadX, layout.Top + 1d, bandWidth, Math.Max(1d, layout.Height - 2d)), 6d));
            }
        }
    }

    private void DrawGridAndReferenceLine(IChartSurface surface)
    {
        var gridPen = new Pen(GridBrush, 1d);
        foreach (var tick in _xTicks)
        {
            if (Math.Abs(tick - 1d) < 1e-9d)
            {
                continue;
            }

            var x = X(tick);
            if (x < _plotLeft - 0.5d || x > _plotRight + 0.5d)
            {
                continue;
            }

            surface.DrawLine(gridPen, new Point(x, _rowsTop), new Point(x, _axisY));
        }

        var referenceX = X(1d);
        if (referenceX >= _plotLeft - 0.5d && referenceX <= _plotRight + 0.5d)
        {
            var referencePen = new Pen(
                new ImmutableSolidColorBrush(s_invalidLineColor),
                1.2d,
                new DashStyle([4d, 4d], 0d));
            surface.DrawLine(referencePen, new Point(referenceX, _rowsTop), new Point(referenceX, _axisY));
        }
    }

    private void DrawAxis(IChartSurface surface, double width, double height)
    {
        var axisPen = new Pen(AxisBrush, 1d);
        surface.DrawLine(axisPen, new Point(_plotLeft, _axisY), new Point(_plotRight, _axisY));

        foreach (var tick in _xTicks)
        {
            var x = X(tick);
            if (x < _plotLeft - 0.5d || x > _plotRight + 0.5d)
            {
                continue;
            }

            surface.DrawLine(axisPen, new Point(x, _axisY), new Point(x, _axisY + 4d));
            var isReference = Math.Abs(tick - 1d) < 1e-9d;
            var label = Label(
                FormatTick(tick),
                11d,
                isReference ? TextBrush : SecondaryTextBrush,
                isReference ? FontWeight.SemiBold : FontWeight.Normal);
            var labelX = Math.Clamp(x - label.Width / 2d, PadX, Math.Max(PadX, width - PadX - label.Width));
            surface.DrawText(label, new Point(labelX, _axisY + 8d));
        }

        if (height - _axisY >= 42d)
        {
            var title = Label("风险比（试验组 vs 参照组，对数刻度）", 11d, SecondaryTextBrush);
            surface.DrawText(
                title,
                new Point((_plotLeft + _plotRight) / 2d - title.Width / 2d, _axisY + 26d));
        }
    }

    private void DrawColumnHeader(IChartSurface surface, double width)
    {
        var labelHeader = Label("亚组", 11d, SecondaryTextBrush, FontWeight.SemiBold);
        surface.DrawText(labelHeader, new Point(_labelLeft, PadTop + 6d));

        DrawCentered(surface, "试验组", _expCenter, PadTop + 4d, 11d, SecondaryTextBrush, FontWeight.SemiBold);
        DrawCentered(surface, "事件/例数", _expCenter, PadTop + 19d, 10.5d, SecondaryTextBrush, FontWeight.Normal);
        DrawCentered(surface, "参照组", _refCenter, PadTop + 4d, 11d, SecondaryTextBrush, FontWeight.SemiBold);
        DrawCentered(surface, "事件/例数", _refCenter, PadTop + 19d, 10.5d, SecondaryTextBrush, FontWeight.Normal);

        var ratioHeader = Label("HR (95% CI)", 11d, SecondaryTextBrush, FontWeight.SemiBold);
        surface.DrawText(ratioHeader, new Point(_ratioLeft, PadTop + 6d));

        surface.DrawLine(
            new Pen(AxisBrush, 1d),
            new Point(PadX, _rowsTop - 4d),
            new Point(width - PadX, _rowsTop - 4d));
    }

    private void DrawCentered(
        IChartSurface surface,
        string text,
        double centerX,
        double top,
        double size,
        IBrush brush,
        FontWeight weight)
    {
        var label = Label(text, size, brush, weight);
        surface.DrawText(label, new Point(centerX - label.Width / 2d, top));
    }

    private void DrawRows(IChartSurface surface, ForestPlotData data, double width, bool export)
    {
        var accentBrush = new ImmutableSolidColorBrush(s_accent);
        var whiteBrush = new ImmutableSolidColorBrush(Colors.White);
        var whitePen = new ImmutablePen(whiteBrush, 1d);
        var reveal = Math.Clamp(export ? 1d : EaseOut(Math.Clamp(CurrentReveal, 0d, 1d)), 0d, 1d);

        foreach (var layout in _rowLayouts)
        {
            var row = layout.Row;
            var centerY = layout.Top + layout.Height / 2d;

            if (layout.IsDimensionHeader)
            {
                var title = Label(row.Label, 12d, accentBrush, FontWeight.SemiBold);
                surface.DrawText(title, new Point(_labelLeft, centerY - title.Height / 2d));
                if (ShowInteractionP)
                {
                    var pText = $"交互作用 P = {ForestPlotData.FormatP(layout.InteractionP)}";
                    var pLabel = Label(pText, 11d, SecondaryTextBrush);
                    surface.DrawText(pLabel, new Point(width - PadX - 10d - pLabel.Width, centerY - pLabel.Height / 2d));
                }

                continue;
            }

            var hovered = !export && layout.Index == _hoverRow;
            var isOverall = row.IsOverall;
            var size = isOverall ? 13d : 12.5d;
            var weight = isOverall ? FontWeight.SemiBold : FontWeight.Normal;
            var indent = isOverall || row.Dimension is null ? 0d : LabelIndent;
            var maxLabelWidth = Math.Max(40d, _labelWidth - indent - 6d);
            var label = Label(row.Label, size, TextBrush, weight);
            if (label.Width > maxLabelWidth)
            {
                label = ChartTextFactory.CreateBlock(
                    TextElement.GetFontFamily(this),
                    row.Label,
                    size,
                    TextBrush,
                    maxLabelWidth,
                    1,
                    TextTrimming.CharacterEllipsis,
                    weight);
            }

            surface.DrawText(label, new Point(_labelLeft + indent, centerY - label.Height / 2d));

            var expText = Label(
                ForestPlotData.FormatEvents(row.ExperimentalEvents, row.ExperimentalTotal),
                12d,
                TextBrush,
                weight);
            surface.DrawText(expText, new Point(_expCenter - expText.Width / 2d, centerY - expText.Height / 2d));

            var refText = Label(
                ForestPlotData.FormatEvents(row.ReferenceEvents, row.ReferenceTotal),
                12d,
                TextBrush,
                weight);
            surface.DrawText(refText, new Point(_refCenter - refText.Width / 2d, centerY - refText.Height / 2d));

            var ratioText = Label(
                ForestPlotData.FormatHazardRatioCi(row),
                12d,
                row.IsEstimable ? TextBrush : SecondaryTextBrush,
                weight);
            surface.DrawText(ratioText, new Point(_ratioLeft, centerY - ratioText.Height / 2d));

            if (!row.IsEstimable
                || row.HazardRatio is not { } hazardRatio
                || row.LowerLimit is not { } lower
                || row.UpperLimit is not { } upper)
            {
                var notEstimable = Label(ForestPlotData.NotEstimable, 11d, SecondaryTextBrush, FontWeight.Medium);
                surface.DrawText(notEstimable, new Point(_plotLeft + 8d, centerY - notEstimable.Height / 2d));
                continue;
            }

            var centerX = X(hazardRatio);
            var lowerX = X(lower);
            var upperX = X(upper);
            var drawnLowerX = centerX - (centerX - lowerX) * reveal;
            var drawnUpperX = centerX + (upperX - centerX) * reveal;
            var linePen = new ImmutablePen(
                accentBrush,
                isOverall ? 2.1d : hovered ? 2d : 1.5d,
                lineCap: PenLineCap.Round);
            var capHalf = isOverall ? 4.6d : 4d;

            using (surface.PushOpacity(0.25d + 0.75d * reveal))
            {
                surface.DrawLine(linePen, new Point(drawnLowerX, centerY), new Point(drawnUpperX, centerY));
                surface.DrawLine(linePen, new Point(drawnLowerX, centerY - capHalf), new Point(drawnLowerX, centerY + capHalf));
                surface.DrawLine(linePen, new Point(drawnUpperX, centerY - capHalf), new Point(drawnUpperX, centerY + capHalf));

                if (isOverall)
                {
                    var halfWidth = hovered ? 7d : 6.2d;
                    var halfHeight = hovered ? 6.2d : 5.6d;
                    var diamond = new ChartPath()
                        .MoveTo(new Point(centerX - halfWidth, centerY))
                        .LineTo(new Point(centerX, centerY - halfHeight))
                        .LineTo(new Point(centerX + halfWidth, centerY))
                        .LineTo(new Point(centerX, centerY + halfHeight))
                        .Close();
                    surface.DrawPath(diamond, accentBrush, hovered ? new ImmutablePen(whiteBrush, 1.6d) : whitePen);
                }
                else
                {
                    var weightScale = _maxWeight > 0d ? Math.Sqrt(Math.Max(0d, row.Weight) / _maxWeight) : 0d;
                    var half = (3.2d + 2.8d * weightScale) * (hovered ? 1.18d : 1d);
                    surface.DrawRectangle(
                        accentBrush,
                        hovered ? new ImmutablePen(whiteBrush, 1.6d) : whitePen,
                        new RoundedRect(new Rect(centerX - half, centerY - half, half * 2d, half * 2d), 1.5d));
                }
            }
        }
    }

    private static double EaseOut(double t) => 1d - Math.Pow(1d - t, 3d);

    private static string FormatTick(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Measured text for the chart renderer (works on screen and in SVG export).</summary>
    private ChartText Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal)
        => ChartTextFactory.Create(TextElement.GetFontFamily(this), text, size, brush, weight);

    private sealed record RowLayout(
        int Index,
        ForestRow Row,
        double Top,
        double Height,
        string? Dimension,
        double? InteractionP,
        bool IsDimensionHeader)
    {
        public bool IsDataRow => !IsDimensionHeader;
    }
}
