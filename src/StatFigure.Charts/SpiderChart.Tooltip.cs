using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Spider;

namespace StatFigure.Charts;

/// <summary>Hover detail card drawn above the plot by <see cref="SpiderChart"/>.</summary>
public sealed partial class SpiderChart
{
    private const double TooltipPadding = 14d;
    private const double TooltipHeaderTop = TooltipPadding - 1d;
    private const double TooltipHeaderHeight = 22d;
    private const double TooltipBadgeHeight = 20d;
    private const double TooltipDividerY = TooltipHeaderTop + TooltipHeaderHeight + 8d;

    private bool _pointerInside;
    private int _hoverSubject = -1;
    private int _hoverPoint = -1;

    private void RenderTooltip(DrawingContext context)
    {
        var data = Data;
        if (!_pointerInside || data is null || _hoverSubject < 0 || _hoverSubject >= data.Subjects.Count)
        {
            return;
        }

        var subject = data.Subjects[_hoverSubject];
        if (_hoverPoint < 0 || _hoverPoint >= subject.Points.Count)
        {
            return;
        }

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 1d || height <= 1d)
        {
            return;
        }

        var point = subject.Points[_hoverPoint];
        var card = BuildPointCard(data, subject, point);
        var anchorX = X(point.TimeDays);
        var anchorY = Y(point.PercentChange);
        var (cardX, cardY) = PlaceTooltipCard(width, height, anchorX, anchorY, card.Width, card.Height);
        PaintTooltipCard(new AvaloniaChartSurface(context), card, cardX, cardY);
    }

    /// <summary>Places a card beside the hovered node, flipping sides and clamping so it always stays inside the chart.</summary>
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

    private TooltipCard BuildPointCard(SpiderPlotData data, SpiderSubject subject, SpiderVisitPoint point)
    {
        const double cardWidth = 304d;
        const double labelWidth = 66d;
        var innerWidth = cardWidth - TooltipPadding * 2d;
        var valueWidth = innerWidth - labelWidth;

        var categoryColor = PoolChartDefaults.ResponseColor(subject.Category);
        var title = Label(subject.SubjectId, 13.5d, TextBrush, FontWeight.SemiBold);
        var badge = Label($"{subject.ResponseCode} {subject.ResponseLabel}", 11d, new ImmutableSolidColorBrush(categoryColor), FontWeight.SemiBold);
        var badgeBackground = new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(categoryColor, 0.14d));

        var responseSource = subject.CategoryFromResponse
            ? $"{data.ResponseDatasetName} · {data.ResponseParameterCode}"
            : "RECIST 阈值推断";
        var rows = new List<TooltipRow>
        {
            new("受试者", subject.UniqueId, null),
            new("治疗组", subject.Group, PoolChartDefaults.SeriesColor(Palette, subject.GroupIndex)),
            new("评估访视", point.Visit, null),
            new("评估日期", FormatPointDate(point), null),
            new("百分比变化", SpiderPlotData.FormatPercent(point.PercentChange), null),
            new("当前评估值", data.FormatValueWithUnit(point.Value), null),
            new("基线值", data.FormatValueWithUnit(subject.Baseline), null),
            new("绝对变化", data.FormatValueWithUnit(point.Change, signed: true), null),
            new("最佳变化", $"{SpiderPlotData.FormatPercent(subject.BestPercentChange)} · {subject.BestVisit}", null),
            new("评估次数", $"{subject.AssessmentCount} 次", null),
            new("缓解依据", responseSource, null),
        };

        PrepareTooltipRows(rows, valueWidth);
        var totalHeight = LayoutTooltipRows(rows);
        return new TooltipCard(cardWidth, totalHeight, labelWidth, title, badge, badgeBackground, rows);
    }

    private static string FormatPointDate(SpiderVisitPoint point)
    {
        if (point.IsBaseline)
        {
            return string.IsNullOrWhiteSpace(point.Date) ? "基线" : $"{point.Date} · 基线";
        }

        var dayValue = point.StudyDay ?? point.TimeDays;
        var day = $"第 {SpiderPlotData.FormatDay(dayValue)} 天";
        return string.IsNullOrWhiteSpace(point.Date) ? day : $"{point.Date} · {day}";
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
