using System.Globalization;
using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Forest;

namespace StatFigure.Charts;

/// <summary>Hover detail card drawn above the plot by <see cref="ForestChart"/>.</summary>
public sealed partial class ForestChart
{
    private const double TooltipPadding = 14d;
    private const double TooltipHeaderTop = TooltipPadding - 1d;
    private const double TooltipHeaderHeight = 22d;
    private const double TooltipBadgeHeight = 20d;
    private const double TooltipDividerY = TooltipHeaderTop + TooltipHeaderHeight + 8d;

    private static readonly Color s_referenceColor = Color.Parse("#64748B");

    private bool _pointerInside;
    private int _hoverRow = -1;

    private void RenderTooltip(DrawingContext context)
    {
        var data = Data;
        if (!_pointerInside || data is null || _hoverRow < 0 || _hoverRow >= _rowLayouts.Count)
        {
            return;
        }

        var layout = _rowLayouts[_hoverRow];
        if (!layout.IsDataRow || layout.Index != _hoverRow)
        {
            return;
        }

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 1d || height <= 1d)
        {
            return;
        }

        var row = layout.Row;
        var card = BuildRowCard(data, row, layout.Dimension);
        var anchorY = layout.Top + layout.Height / 2d;
        var anchorX = row.IsEstimable && row.HazardRatio is { } hazardRatio
            ? X(hazardRatio)
            : (_plotLeft + _plotRight) / 2d;
        var (cardX, cardY) = PlaceTooltipCard(width, height, anchorX, anchorY, card.Width, card.Height);
        PaintTooltipCard(new AvaloniaChartSurface(context), card, cardX, cardY);
    }

    /// <summary>Places a card beside the hovered row marker, flipping sides and clamping so it always stays inside the chart.</summary>
    private static (double X, double Y) PlaceTooltipCard(
        double width,
        double height,
        double anchorX,
        double anchorY,
        double cardWidth,
        double cardHeight)
    {
        var cardX = anchorX + 18d;
        if (cardX + cardWidth > width - 8d)
        {
            cardX = anchorX - 18d - cardWidth;
        }

        cardX = Math.Clamp(cardX, 8d, Math.Max(8d, width - cardWidth - 8d));
        var cardY = Math.Clamp(anchorY - cardHeight / 2d, 8d, Math.Max(8d, height - cardHeight - 8d));
        return (cardX, cardY);
    }

    private TooltipCard BuildRowCard(ForestPlotData data, ForestRow row, string? dimension)
    {
        const double cardWidth = 310d;
        const double labelWidth = 92d;
        var innerWidth = cardWidth - TooltipPadding * 2d;
        var valueWidth = innerWidth - labelWidth;

        var badgeText = row.IsOverall ? "总体" : dimension ?? "亚组";
        var badge = Label(badgeText, 11d, new ImmutableSolidColorBrush(s_accent), FontWeight.SemiBold);
        var badgeBackground = new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(s_accent, 0.14d));
        var titleWidth = Math.Max(80d, innerWidth - badge.Width - 22d);
        var title = ChartTextFactory.CreateBlock(
            TextElement.GetFontFamily(this),
            row.Label,
            13.5d,
            TextBrush,
            titleWidth,
            1,
            TextTrimming.CharacterEllipsis,
            FontWeight.SemiBold);

        var rows = new List<TooltipRow>
        {
            new("治疗组对比", data.ComparisonLabel, null),
            new("试验组事件/例数", FormatEventsWithPercent(row.ExperimentalEvents, row.ExperimentalTotal), s_accent),
            new("参照组事件/例数", FormatEventsWithPercent(row.ReferenceEvents, row.ReferenceTotal), s_referenceColor),
            new("合计事件/例数", ForestPlotData.FormatEvents(row.Events, row.Total), null),
            new("风险比 (95% CI)", ForestPlotData.FormatHazardRatioCi(row), null),
            new("对数 HR（SE）", FormatLogHazardRatio(row), null),
            new("Log-rank P", ForestPlotData.FormatP(row.LogRankP), null),
        };

        if (!row.IsOverall)
        {
            rows.Add(new TooltipRow("交互作用 P", ForestPlotData.FormatP(row.InteractionP), null));
        }

        PrepareTooltipRows(rows, valueWidth);
        var totalHeight = LayoutTooltipRows(rows);
        return new TooltipCard(cardWidth, totalHeight, labelWidth, title, badge, badgeBackground, rows);
    }

    private static string FormatEventsWithPercent(int events, int total)
    {
        var text = ForestPlotData.FormatEvents(events, total);
        if (total <= 0)
        {
            return text;
        }

        var percent = events / (double)total * 100d;
        return $"{text}（{percent.ToString("0.0", CultureInfo.InvariantCulture)}%）";
    }

    private static string FormatLogHazardRatio(ForestRow row)
    {
        if (row.LogHazardRatio is not { } logHr || row.StandardError is not { } se)
        {
            return "—";
        }

        return $"{logHr.ToString("0.000", CultureInfo.InvariantCulture)}（{se.ToString("0.000", CultureInfo.InvariantCulture)}）";
    }

    private void PrepareTooltipRows(List<TooltipRow> rows, double valueWidth)
    {
        var family = TextElement.GetFontFamily(this);
        foreach (var row in rows)
        {
            row.LabelText = Label(row.Label, 12d, SecondaryTextBrush);
            row.ValueText = ChartTextFactory.CreateBlock(
                family,
                row.Value,
                12d,
                TextBrush,
                Math.Max(40d, valueWidth - (row.Dot is null ? 0d : 14d)),
                2,
                TextTrimming.CharacterEllipsis);
        }
    }

    private static double LayoutTooltipRows(List<TooltipRow> rows)
    {
        var y = TooltipDividerY + 10d;
        foreach (var row in rows)
        {
            row.Top = y;
            row.Height = Math.Max(19d, row.ValueText!.Height + 2d);
            y += row.Height;
        }

        return y + TooltipPadding - 4d;
    }

    private void PaintTooltipCard(IChartSurface surface, TooltipCard card, double cardX, double cardY)
    {
        var shadows = new BoxShadows(new BoxShadow
        {
            OffsetX = 0d,
            OffsetY = 8d,
            Blur = 24d,
            Spread = -4d,
            Color = Color.FromArgb(0x30, 0x0F, 0x17, 0x2A),
        });

        surface.DrawRectangle(
            TooltipBackgroundBrush,
            new Pen(TooltipBorderBrush, 1d),
            new RoundedRect(new Rect(cardX, cardY, card.Width, card.Height), 12d),
            shadows);

        surface.DrawText(
            card.Title,
            new Point(cardX + TooltipPadding, cardY + TooltipHeaderTop + (TooltipHeaderHeight - card.Title.Height) / 2d));

        var badgeWidth = card.Badge.Width + 18d;
        var badgeRect = new Rect(
            cardX + card.Width - TooltipPadding - badgeWidth,
            cardY + TooltipHeaderTop + (TooltipHeaderHeight - TooltipBadgeHeight) / 2d,
            badgeWidth,
            TooltipBadgeHeight);
        surface.DrawRectangle(card.BadgeBackground, null, new RoundedRect(badgeRect, TooltipBadgeHeight / 2d));
        surface.DrawText(
            card.Badge,
            new Point(badgeRect.X + (badgeWidth - card.Badge.Width) / 2d, badgeRect.Y + (TooltipBadgeHeight - card.Badge.Height) / 2d));

        surface.DrawLine(
            new Pen(TooltipBorderBrush, 1d),
            new Point(cardX + TooltipPadding, cardY + TooltipDividerY),
            new Point(cardX + card.Width - TooltipPadding, cardY + TooltipDividerY));

        foreach (var row in card.Rows)
        {
            var top = cardY + row.Top;
            var center = top + row.Height / 2d;
            surface.DrawText(row.LabelText!, new Point(cardX + TooltipPadding, center - row.LabelText!.Height / 2d));

            var valueX = cardX + TooltipPadding + card.LabelWidth;
            if (row.Dot is { } dot)
            {
                surface.DrawRectangle(
                    new ImmutableSolidColorBrush(dot),
                    null,
                    new RoundedRect(new Rect(valueX, center - 4d, 8d, 8d), 4d));
                valueX += 14d;
            }

            surface.DrawText(row.ValueText!, new Point(valueX, top + (row.Height - row.ValueText!.Height) / 2d));
        }
    }

    private sealed class TooltipCard
    {
        public TooltipCard(
            double width,
            double height,
            double labelWidth,
            ChartText title,
            ChartText badge,
            IBrush badgeBackground,
            List<TooltipRow> rows)
        {
            Width = width;
            Height = height;
            LabelWidth = labelWidth;
            Title = title;
            Badge = badge;
            BadgeBackground = badgeBackground;
            Rows = rows;
        }

        public double Width { get; }

        public double Height { get; }

        public double LabelWidth { get; }

        public ChartText Title { get; }

        public ChartText Badge { get; }

        public IBrush BadgeBackground { get; }

        public List<TooltipRow> Rows { get; }
    }

    private sealed class TooltipRow
    {
        public TooltipRow(string label, string value, Color? dot)
        {
            Label = label;
            Value = value;
            Dot = dot;
        }

        public string Label { get; }

        public string Value { get; }

        public Color? Dot { get; }

        public ChartText? LabelText { get; set; }

        public ChartText? ValueText { get; set; }

        public double Top { get; set; }

        public double Height { get; set; }
    }
}
