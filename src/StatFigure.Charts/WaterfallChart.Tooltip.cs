using System.Globalization;
using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Waterfall;

namespace StatFigure.Charts;

/// <summary>Hover detail card drawn above the plot by <see cref="WaterfallChart"/>.</summary>
public sealed partial class WaterfallChart
{
    private const double TooltipPadding = 14d;
    private const double TooltipHeaderTop = TooltipPadding - 1d;
    private const double TooltipHeaderHeight = 22d;
    private const double TooltipBadgeHeight = 20d;
    private const double TooltipDividerY = TooltipHeaderTop + TooltipHeaderHeight + 8d;

    private Point _pointer;
    private bool _pointerInside;
    private int _hoverIndex = -1;

    private void RenderTooltip(DrawingContext context)
    {
        var data = Data;
        if (!_pointerInside || data is null || _hoverIndex < 0 || _hoverIndex >= data.Subjects.Count)
        {
            return;
        }

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 1d || height <= 1d)
        {
            return;
        }

        var subject = data.Subjects[_hoverIndex];
        var card = BuildSubjectCard(data, subject);
        var anchorY = _slotWidth > 0d ? Y(subject.PercentChange) : _pointer.Y;
        var (cardX, cardY) = PlaceTooltipCard(width, height, _pointer.X, anchorY, card.Width, card.Height);
        PaintTooltipCard(new AvaloniaChartSurface(context), card, cardX, cardY);
    }

    /// <summary>Places a card beside the pointer, flipping sides and clamping so it always stays inside the chart.</summary>
    private static (double X, double Y) PlaceTooltipCard(
        double width,
        double height,
        double pointerX,
        double anchorY,
        double cardWidth,
        double cardHeight)
    {
        var cardX = pointerX + 18d;
        if (cardX + cardWidth > width - 8d)
        {
            cardX = pointerX - 18d - cardWidth;
        }

        cardX = Math.Clamp(cardX, 8d, Math.Max(8d, width - cardWidth - 8d));
        var cardY = Math.Clamp(anchorY - cardHeight / 2d, 8d, Math.Max(8d, height - cardHeight - 8d));
        return (cardX, cardY);
    }

    private TooltipCard BuildSubjectCard(WaterfallPlotData data, WaterfallSubject subject)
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
            new("最佳变化", WaterfallPlotData.FormatPercent(subject.PercentChange), null),
            new("最佳评估值", data.FormatValueWithUnit(subject.BestValue), null),
            new("基线值", data.FormatValueWithUnit(subject.Baseline), null),
            new("绝对变化", data.FormatValueWithUnit(subject.Change, signed: true), null),
            new("评估访视", subject.Visit ?? "—", null),
            new("评估日期", FormatAssessmentDate(subject), null),
            new("评估次数", $"{subject.AssessmentCount} 次", null),
            new("缓解依据", responseSource, null),
        };

        PrepareTooltipRows(rows, valueWidth);
        var totalHeight = LayoutTooltipRows(rows);
        return new TooltipCard(cardWidth, totalHeight, labelWidth, title, badge, badgeBackground, rows);
    }

    private static string FormatAssessmentDate(WaterfallSubject subject)
    {
        var day = subject.StudyDay is { } value
            ? $"第 {value.ToString("0.#", CultureInfo.InvariantCulture)} 天"
            : null;
        if (string.IsNullOrWhiteSpace(subject.Date))
        {
            return day ?? "—";
        }

        return day is null ? subject.Date! : $"{subject.Date} · {day}";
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
