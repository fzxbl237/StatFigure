using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using StatFigure.Core.Charts.Km;

namespace StatFigure.Charts;

/// <summary>Hover crosshair card drawn above the plot by the overlay layer of <see cref="KmChart"/>.</summary>
public sealed partial class KmChart
{
    private static readonly IBrush s_badgeBackground = new ImmutableSolidColorBrush(Color.Parse("#EAF1FF"));
    private static readonly IBrush s_badgeForeground = new ImmutableSolidColorBrush(Color.Parse("#2563EB"));

    private Point _pointer;
    private bool _pointerInside;

    private void RenderTooltip(DrawingContext context)
    {
        var data = Data;
        if (!_pointerInside || data is null || data.Groups.Count == 0)
        {
            return;
        }

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 1d || height <= 1d)
        {
            return;
        }

        // Hovering a median annotation opens the median / 95% CI popup instead of the time card.
        if (_medianHoverGroup >= 0)
        {
            foreach (var hit in _medianHits)
            {
                if (hit.GroupIndex == _medianHoverGroup)
                {
                    RenderMedianPopup(context, data, hit);
                    return;
                }
            }
        }

        const double cardWidth = 304d;
        const double padding = 14d;
        const double headerHeight = 22d;
        const double badgeHeight = 20d;
        const double blockHeight = 40d;
        var innerWidth = cardWidth - padding * 2d;

        var title = Text(string.Concat("t = ", data.FormatTime(_hoverTime)), 13d, TextBrush, FontWeight.SemiBold);
        var badge = Text(data.ParameterCode, 11d, s_badgeForeground, FontWeight.SemiBold);
        var badgeWidth = badge.Width + 18d;

        var headerTop = padding - 1d;
        var dividerY = headerTop + headerHeight + 8d;
        var bodyTop = dividerY + 10d;
        var totalHeight = bodyTop + data.Groups.Count * blockHeight + padding - 6d;

        // Place the card beside the pointer, flipping sides and clamping so it always stays inside the chart.
        var cardX = _pointer.X + 18d;
        if (cardX + cardWidth > width - 8d)
        {
            cardX = _pointer.X - 18d - cardWidth;
        }

        cardX = Math.Clamp(cardX, 8d, Math.Max(8d, width - cardWidth - 8d));
        var cardY = Math.Clamp(_pointer.Y - totalHeight / 2d, 8d, Math.Max(8d, height - totalHeight - 8d));

        var shadows = new BoxShadows(new BoxShadow
        {
            OffsetX = 0d,
            OffsetY = 8d,
            Blur = 24d,
            Spread = -4d,
            Color = Color.FromArgb(0x30, 0x0F, 0x17, 0x2A),
        });

        context.DrawRectangle(
            TooltipBackgroundBrush,
            new Pen(TooltipBorderBrush, 1d),
            new RoundedRect(new Rect(cardX, cardY, cardWidth, totalHeight), 12d),
            shadows);

        // Header: hovered time and parameter badge.
        context.DrawText(title, new Point(cardX + padding, cardY + headerTop + (headerHeight - title.Height) / 2d));
        var badgeRect = new Rect(
            cardX + cardWidth - padding - badgeWidth,
            cardY + headerTop + (headerHeight - badgeHeight) / 2d,
            badgeWidth,
            badgeHeight);
        context.DrawRectangle(s_badgeBackground, null, new RoundedRect(badgeRect, badgeHeight / 2d));
        context.DrawText(badge, new Point(badgeRect.X + (badgeWidth - badge.Width) / 2d, badgeRect.Y + (badgeHeight - badge.Height) / 2d));

        context.DrawLine(
            new Pen(TooltipBorderBrush, 1d),
            new Point(cardX + padding, cardY + dividerY),
            new Point(cardX + cardWidth - padding, cardY + dividerY));

        for (var i = 0; i < data.Groups.Count; i++)
        {
            var group = data.Groups[i];
            var top = cardY + bodyTop + i * blockHeight;
            var color = PoolChartDefaults.SeriesColor(Palette, group.ColorIndex);
            var active = _hoverTime <= group.LastObservationTime + 1e-9d && group.PointAt(_hoverTime) is not null;
            var point = active ? group.PointAt(_hoverTime) : null;

            // Row 1: colour dot, group name and survival estimate.
            context.DrawEllipse(
                new ImmutableSolidColorBrush(color),
                null,
                new Point(cardX + padding + 4d, top + 10d),
                4d,
                4d);
            var name = Text(group.Name, 12d, TextBrush, FontWeight.Medium);
            context.DrawText(name, new Point(cardX + padding + 14d, top + 10d - name.Height / 2d));

            var valueText = point is { } p
                ? string.Create(CultureInfo.InvariantCulture, $"{(p.Survival * 100d):0.0}%")
                : "—";
            var value = Text(valueText, 13d, TextBrush, FontWeight.SemiBold);
            context.DrawText(value, new Point(cardX + cardWidth - padding - value.Width, top + 10d - value.Height / 2d));

            // Row 2: number at risk and (when enabled) the confidence interval.
            var detailText = point is { } q
                ? ShowConfidenceInterval
                    ? string.Create(
                        CultureInfo.InvariantCulture,
                        $"风险人数 {group.AtRiskAt(_hoverTime)} · 95% CI {(q.Lower * 100d):0.0}%–{(q.Upper * 100d):0.0}%")
                    : string.Create(CultureInfo.InvariantCulture, $"风险人数 {group.AtRiskAt(_hoverTime)}")
                : "已超出该组随访时间";
            var detail = Text(detailText, 11d, SecondaryTextBrush);
            detail.MaxTextWidth = Math.Max(40d, innerWidth - 14d);
            detail.MaxLineCount = 1;
            detail.Trimming = TextTrimming.CharacterEllipsis;
            context.DrawText(detail, new Point(cardX + padding + 14d, top + 21d));
        }
    }

    /// <summary>Popup card anchored to a median annotation: median survival and its 95% confidence interval.</summary>
    private void RenderMedianPopup(DrawingContext context, KmPlotData data, MedianHit hit)
    {
        var group = data.Groups[hit.GroupIndex];
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 1d || height <= 1d || group.MedianSurvival is not { } median)
        {
            return;
        }

        const double cardWidth = 312d;
        const double padding = 14d;
        const double headerHeight = 22d;
        const double badgeHeight = 20d;
        var innerWidth = cardWidth - padding * 2d;
        var color = PoolChartDefaults.SeriesColor(Palette, group.ColorIndex);

        var title = Text(group.Name, 13d, TextBrush, FontWeight.SemiBold);
        var badge = Text("中位生存期", 11d, s_badgeForeground, FontWeight.SemiBold);
        var badgeWidth = badge.Width + 18d;

        var caption = Text("中位生存期 · Median Survival", 11d, SecondaryTextBrush);
        var value = Text(data.FormatTime(median), 22d, TextBrush, FontWeight.SemiBold);
        var ciLabel = Text("95% CI", 11.5d, SecondaryTextBrush, FontWeight.Medium);
        var ciValue = Text(data.FormatMedianCi(group), 12.5d, TextBrush, FontWeight.Medium);
        var stats = Text(
            string.Create(CultureInfo.InvariantCulture, $"n={group.SubjectCount} · 事件 {group.EventCount} · 删失 {group.CensoredCount}"),
            11.5d,
            SecondaryTextBrush);

        var headerTop = padding - 1d;
        var dividerY = headerTop + headerHeight + 8d;
        var bodyTop = dividerY + 10d;
        var valueTop = bodyTop + 16d;
        var ciTop = valueTop + value.Height + 10d;
        var statsTop = ciTop + ciValue.Height + 10d;
        var totalHeight = statsTop + stats.Height + padding - 4d;

        // Anchor above the marker, flipping below when there is no room, and keep inside the control.
        var cardX = hit.Marker.X + 16d;
        if (cardX + cardWidth > width - 8d)
        {
            cardX = hit.Marker.X - 16d - cardWidth;
        }

        cardX = Math.Clamp(cardX, 8d, Math.Max(8d, width - cardWidth - 8d));
        var cardY = hit.Marker.Y - totalHeight - 16d;
        if (cardY < 8d)
        {
            cardY = hit.Marker.Y + 18d;
        }

        cardY = Math.Clamp(cardY, 8d, Math.Max(8d, height - totalHeight - 8d));

        var shadows = new BoxShadows(new BoxShadow
        {
            OffsetX = 0d,
            OffsetY = 8d,
            Blur = 24d,
            Spread = -4d,
            Color = Color.FromArgb(0x30, 0x0F, 0x17, 0x2A),
        });

        context.DrawRectangle(
            TooltipBackgroundBrush,
            new Pen(TooltipBorderBrush, 1d),
            new RoundedRect(new Rect(cardX, cardY, cardWidth, totalHeight), 12d),
            shadows);

        // Header: group colour dot, group name and badge.
        context.DrawEllipse(
            new ImmutableSolidColorBrush(color),
            null,
            new Point(cardX + padding + 4d, cardY + headerTop + headerHeight / 2d),
            4.5d,
            4.5d);
        context.DrawText(title, new Point(cardX + padding + 14d, cardY + headerTop + (headerHeight - title.Height) / 2d));
        var badgeRect = new Rect(
            cardX + cardWidth - padding - badgeWidth,
            cardY + headerTop + (headerHeight - badgeHeight) / 2d,
            badgeWidth,
            badgeHeight);
        context.DrawRectangle(s_badgeBackground, null, new RoundedRect(badgeRect, badgeHeight / 2d));
        context.DrawText(badge, new Point(badgeRect.X + (badgeWidth - badge.Width) / 2d, badgeRect.Y + (badgeHeight - badge.Height) / 2d));

        context.DrawLine(
            new Pen(TooltipBorderBrush, 1d),
            new Point(cardX + padding, cardY + dividerY),
            new Point(cardX + cardWidth - padding, cardY + dividerY));

        // Median value.
        context.DrawText(caption, new Point(cardX + padding, cardY + bodyTop));
        context.DrawText(value, new Point(cardX + padding, cardY + valueTop));

        // 95% CI row, value in a soft pill.
        context.DrawText(ciLabel, new Point(cardX + padding, cardY + ciTop + (ciValue.Height - ciLabel.Height) / 2d));
        var ciValueX = cardX + padding + 50d;
        var pillWidth = Math.Min(innerWidth - 50d, ciValue.Width + 16d);
        context.DrawRectangle(
            new ImmutableSolidColorBrush(Color.Parse("#F1F5F9")),
            null,
            new RoundedRect(new Rect(ciValueX, cardY + ciTop - 2d, pillWidth, ciValue.Height + 4d), 6d));
        context.DrawText(ciValue, new Point(ciValueX + 8d, cardY + ciTop));

        context.DrawText(stats, new Point(cardX + padding, cardY + statsTop));
    }
}
