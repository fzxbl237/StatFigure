using System.Globalization;
using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Box;

namespace StatFigure.Charts;

/// <summary>Hover detail card drawn above the plot by <see cref="BoxChart"/>.</summary>
public sealed partial class BoxChart
{
    private const double TooltipPadding = 14d;
    private const double TooltipHeaderTop = TooltipPadding - 1d;
    private const double TooltipHeaderHeight = 22d;
    private const double TooltipBadgeHeight = 20d;
    private const double TooltipDividerY = TooltipHeaderTop + TooltipHeaderHeight + 8d;

    private bool _pointerInside;
    private int _hoverGroup = -1;

    private void RenderTooltip(DrawingContext context)
    {
        var data = Data;
        if (!_pointerInside || data is null || _hoverGroup < 0 || _hoverGroup >= data.Groups.Count || _groupCount <= 0)
        {
            return;
        }

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 1d || height <= 1d)
        {
            return;
        }

        var group = data.Groups[_hoverGroup];
        var card = BuildGroupCard(data, group);
        var anchorX = CenterX(_hoverGroup);
        var anchorY = Y(group.Median);
        var (cardX, cardY) = PlaceTooltipCard(width, height, anchorX, anchorY, card.Width, card.Height);
        PaintTooltipCard(new AvaloniaChartSurface(context), card, cardX, cardY);
    }

    /// <summary>Places a card beside the hovered group's box, flipping sides and clamping so it always stays inside the chart.</summary>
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

    private TooltipCard BuildGroupCard(BoxPlotData data, BoxGroupData group)
    {
        const double cardWidth = 306d;
        const double labelWidth = 86d;
        var innerWidth = cardWidth - TooltipPadding * 2d;
        var valueWidth = innerWidth - labelWidth;

        var color = PoolChartDefaults.SeriesColor(Palette, group.GroupIndex);
        var badge = Label($"n = {group.ObservationCount}", 11d, new ImmutableSolidColorBrush(color), FontWeight.SemiBold);
        var badgeBackground = new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.14d));
        var titleWidth = Math.Max(80d, innerWidth - badge.Width - 22d);
        var title = ChartTextFactory.CreateBlock(
            TextElement.GetFontFamily(this),
            group.Group,
            13.5d,
            TextBrush,
            titleWidth,
            1,
            TextTrimming.CharacterEllipsis,
            FontWeight.SemiBold);

        var rows = new List<TooltipRow>
        {
            new("观察记录", $"{group.ObservationCount} 条", null),
            new("受试者数", $"{group.SubjectCount} 例", null),
            new("中位数 (Q2)", data.FormatValueWithUnit(group.Median), null),
            new("Q1 – Q3", FormatRange(data, group.Q1, group.Q3), null),
            new("四分位距 (IQR)", data.FormatValueWithUnit(group.Iqr), null),
            new("范围", FormatRange(data, group.Min, group.Max), null),
            new("须线范围", FormatRange(data, group.LowerWhisker, group.UpperWhisker), null),
            new("均值", data.FormatValueWithUnit(group.Mean), null),
            new("离群值", FormatOutliers(data, group), null),
        };

        PrepareTooltipRows(rows, valueWidth);
        var totalHeight = LayoutTooltipRows(rows);
        return new TooltipCard(cardWidth, totalHeight, labelWidth, title, badge, badgeBackground, rows);
    }

    private static string FormatRange(BoxPlotData data, double start, double end)
    {
        var text = $"{BoxPlotData.FormatValue(start)} – {BoxPlotData.FormatValue(end)}";
        return string.IsNullOrEmpty(data.ValueUnit) ? text : $"{text} {data.ValueUnit}";
    }

    private static string FormatOutliers(BoxPlotData data, BoxGroupData group)
    {
        if (!group.HasOutliers)
        {
            return "无";
        }

        const int limit = 6;
        var shown = new List<string>(Math.Min(limit, group.Outliers.Count));
        for (var i = 0; i < group.Outliers.Count && i < limit; i++)
        {
            shown.Add(BoxPlotData.FormatValue(group.Outliers[i]));
        }

        var suffix = group.Outliers.Count > limit ? "…" : string.Empty;
        var text = $"{group.Outliers.Count} 个：{string.Join("、", shown)}{suffix}";
        return string.IsNullOrEmpty(data.ValueUnit) ? text : $"{text} {data.ValueUnit}";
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
