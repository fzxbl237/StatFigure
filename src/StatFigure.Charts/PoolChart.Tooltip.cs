using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.PoolPlot;

namespace StatFigure.Charts;

/// <summary>Hover detail cards drawn above the plot by <see cref="PoolChart"/> and pre-rendered into interactive exports.</summary>
public sealed partial class PoolChart
{
    private const double TooltipPadding = 14d;
    private const double TooltipHeaderTop = TooltipPadding - 1d;
    private const double TooltipHeaderHeight = 22d;
    private const double TooltipBadgeHeight = 20d;
    private const double TooltipDividerY = TooltipHeaderTop + TooltipHeaderHeight + 8d;

    private Point _pointer;
    private bool _pointerInside;
    private int _hoverIndex = -1;
    private PoolPlotMarker? _hoverMarker;
    private int _hoverMarkerSubject = -1;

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
        TooltipCard card;
        double anchorY;
        if (_hoverMarker is { } marker && _hoverMarkerSubject == _hoverIndex)
        {
            card = BuildMarkerCard(data, subject, marker);
            anchorY = _markerHits.Count > 0 && _hoverMarkerSubject >= 0
                ? _markerHits.Where(h => h.SubjectIndex == _hoverMarkerSubject && ReferenceEquals(h.Marker, marker)).Select(h => h.Y).DefaultIfEmpty(_pointer.Y).First()
                : _pointer.Y;
        }
        else
        {
            card = BuildSubjectCard(data, subject);
            anchorY = _contentTop + (_hoverIndex + 0.5d) * _rowHeight;
        }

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

    private TooltipCard BuildSubjectCard(PoolPlotData data, PoolPlotSubject subject)
    {
        const double cardWidth = 286d;
        const double labelWidth = 60d;
        var innerWidth = cardWidth - TooltipPadding * 2d;
        var valueWidth = innerWidth - labelWidth;

        var title = Label(subject.UniqueId, 13d, TextBrush, FontWeight.SemiBold);
        var statusForeground = subject.IsCensored ? PoolChartDefaults.CensoredBadgeForeground : PoolChartDefaults.EventBadgeForeground;
        var statusBackground = subject.IsCensored ? PoolChartDefaults.CensoredBadgeBackground : PoolChartDefaults.EventBadgeBackground;
        var badge = Label(subject.StatusText, 11d, statusForeground, FontWeight.Medium);

        var groupColor = PoolChartDefaults.SeriesColor(Palette, subject.GroupIndex);
        var rows = new List<TooltipRow>
        {
            new("治疗组", subject.Group, groupColor),
            new("持续时间", data.FormatDuration(subject.Duration), null),
            new("事件描述", subject.EventDescription ?? "—", null),
            new("起始日期", subject.StartDate ?? "—", null),
            new(subject.IsCensored ? "截止日期" : "事件日期", subject.EndDate ?? "—", null),
        };

        if (data.HasMarkers)
        {
            rows.Add(new TooltipRow("缓解评估", FormatMarkerSummary(subject), null));
            if (subject.Markers.Count > 0)
            {
                var last = subject.Markers[^1];
                rows.Add(new TooltipRow("最近评估", $"{last.Code} · {data.FormatDuration(last.Time)}", PoolChartDefaults.ResponseColor(last.Category)));
            }
        }

        PrepareTooltipRows(rows, valueWidth);
        var totalHeight = LayoutTooltipRows(rows);
        return new TooltipCard(cardWidth, totalHeight, labelWidth, title, badge, statusBackground, 0d, null, default, rows);
    }

    private TooltipCard BuildMarkerCard(PoolPlotData data, PoolPlotSubject subject, PoolPlotMarker marker)
    {
        const double cardWidth = 248d;
        const double labelWidth = 62d;
        var innerWidth = cardWidth - TooltipPadding * 2d;
        var valueWidth = innerWidth - labelWidth;

        var color = PoolChartDefaults.ResponseColor(marker.Category);
        var title = Label(marker.Code, 13.5d, TextBrush, FontWeight.SemiBold);
        var badge = Label(marker.Label, 11d, TextBrush, FontWeight.Medium);
        var badgeBackground = new ImmutableSolidColorBrush(PoolChartDefaults.WithAlpha(color, 0.14d));

        var rows = new List<TooltipRow>
        {
            new("受试者", $"{subject.SubjectId} · {subject.Group}", null),
            new("评估时间", data.FormatDuration(marker.Time), color),
            new("评估日期", marker.Date ?? "—", null),
            new("评估访视", marker.Visit ?? "—", null),
        };

        PrepareTooltipRows(rows, valueWidth);
        var totalHeight = LayoutTooltipRows(rows);
        return new TooltipCard(cardWidth, totalHeight, labelWidth, title, badge, badgeBackground, 18d, marker.Category, color, rows);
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

        // Header: optional marker shape, title text and status badge.
        var headerCenterY = cardY + TooltipHeaderTop + TooltipHeaderHeight / 2d;
        if (card.MarkerCategory is { } category)
        {
            DrawMarkerShape(surface, new Point(cardX + TooltipPadding + 6d, headerCenterY), 5.2d, category, card.MarkerColor, 1.2d);
        }

        surface.DrawText(
            card.Title,
            new Point(cardX + TooltipPadding + card.TitleOffsetX, cardY + TooltipHeaderTop + (TooltipHeaderHeight - card.Title.Height) / 2d));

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

    private static string FormatMarkerSummary(PoolPlotSubject subject)
    {
        if (subject.Markers.Count == 0)
        {
            return "无记录";
        }

        var parts = new List<string>();
        foreach (var category in Enum.GetValues<ResponseCategory>())
        {
            var count = 0;
            foreach (var marker in subject.Markers)
            {
                if (marker.Category == category)
                {
                    count++;
                }
            }

            if (count > 0)
            {
                parts.Add($"{PoolChartDefaults.ResponseCode(category)} ×{count}");
            }
        }

        return string.Join(" · ", parts);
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
            double titleOffsetX,
            ResponseCategory? markerCategory,
            Color markerColor,
            List<TooltipRow> rows)
        {
            Width = width;
            Height = height;
            LabelWidth = labelWidth;
            Title = title;
            Badge = badge;
            BadgeBackground = badgeBackground;
            TitleOffsetX = titleOffsetX;
            MarkerCategory = markerCategory;
            MarkerColor = markerColor;
            Rows = rows;
        }

        public double Width { get; }

        public double Height { get; }

        public double LabelWidth { get; }

        public ChartText Title { get; }

        public ChartText Badge { get; }

        public IBrush BadgeBackground { get; }

        public double TitleOffsetX { get; }

        public ResponseCategory? MarkerCategory { get; }

        public Color MarkerColor { get; }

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
