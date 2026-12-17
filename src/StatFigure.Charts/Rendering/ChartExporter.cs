using System.Globalization;
using System.Net;
using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace StatFigure.Charts.Rendering;

/// <summary>One KPI card shown in exported SVG/HTML reports.</summary>
public sealed record ChartExportMetric(string Label, string Value, string? Unit = null, string? Caption = null);

/// <summary>One group summary chip shown in exported HTML reports.</summary>
public sealed record ChartExportGroupNote(string Label, string Detail, string? Color = null);

/// <summary>Descriptive metadata wrapped around an exported chart.</summary>
public sealed class ChartExportInfo
{
    public string? Eyebrow { get; init; }

    public required string Title { get; init; }

    public string? Subtitle { get; init; }

    public IReadOnlyList<ChartExportMetric> Metrics { get; init; } = [];

    public IReadOnlyList<ChartExportGroupNote> GroupNotes { get; init; } = [];

    public string? Footer { get; init; }

    public string? Source { get; init; }

    public DateTime GeneratedAt { get; init; } = DateTime.Now;
}

/// <summary>Composes standalone SVG and self-contained HTML reports around a chart drawn through <see cref="IChartSurface"/>.</summary>
public static class ChartExporter
{
    private const double PadX = 28d;
    private const double PadTop = 24d;
    private const double MetricGap = 12d;
    private const double MetricHeight = 62d;
    private const double ChartGap = 4d;
    private const double BottomPad = 14d;

    private static readonly Color Accent = Color.Parse("#2563EB");
    private static readonly Color TextPrimary = Color.Parse("#0F172A");
    private static readonly Color TextSecondary = Color.Parse("#64748B");
    private static readonly Color TextTertiary = Color.Parse("#94A3B8");
    private static readonly Color CardBackground = Color.Parse("#F8FAFC");
    private static readonly Color CardBorder = Color.Parse("#E2E8F0");

    /// <summary>Renders the chart into a standalone SVG document with a title header, metric cards and footer.</summary>
    public static string BuildSvg(
        FontFamily fontFamily,
        ChartExportInfo info,
        double width,
        double chartHeight,
        Action<IChartSurface, double, double> drawChart)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(drawChart);

        var header = LayoutHeader(fontFamily, info, width);
        var chartTop = header.Bottom + ChartGap;
        var footer = LayoutFooter(fontFamily, info, width);
        var footerLineY = chartTop + chartHeight + 6d;
        var footerTextTop = footerLineY + 8d;
        var totalHeight = footerTextTop + footer.Height + BottomPad;

        var surface = new SvgChartSurface(width, totalHeight);
        surface.DrawRectangle(
            new ImmutableSolidColorBrush(Colors.White),
            null,
            new RoundedRect(new Rect(0d, 0d, width, totalHeight)));

        DrawHeader(surface, header, width);
        using (surface.PushTransform(Matrix.CreateTranslation(0d, chartTop)))
        {
            drawChart(surface, width, chartHeight);
        }

        surface.DrawLine(
            new ImmutablePen(new ImmutableSolidColorBrush(CardBorder), 1d),
            new Point(PadX, footerLineY),
            new Point(width - PadX, footerLineY));

        if (footer.Left is { } left)
        {
            surface.DrawText(left, new Point(PadX, footerTextTop));
        }

        if (footer.Right is { } right)
        {
            var rightY = footer.TwoLines ? footerTextTop + 18d : footerTextTop;
            surface.DrawText(right, new Point(width - PadX - right.Width, rightY));
        }

        return surface.Build();
    }

    /// <summary>
    /// Renders the chart into a single-slide PowerPoint presentation (.pptx) made of native, editable shapes.
    /// Charts that emit interactive <c>sf-*</c> hooks (the pool plot) also get a staggered entrance reveal and
    /// click-triggered hover states built from PowerPoint timing XML.
    /// </summary>
    public static byte[] BuildPptx(
        FontFamily fontFamily,
        ChartExportInfo info,
        double width,
        double chartHeight,
        Action<IChartSurface, double, double> drawChart)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(drawChart);

        var header = LayoutHeader(fontFamily, info, width);
        var chartTop = header.Bottom + ChartGap;
        var footer = LayoutFooter(fontFamily, info, width);
        var footerLineY = chartTop + chartHeight + 6d;
        var footerTextTop = footerLineY + 8d;
        var totalHeight = footerTextTop + footer.Height + BottomPad;

        var surface = new PptxChartSurface(width, totalHeight);
        DrawHeader(surface, header, width);
        using (surface.PushTransform(Matrix.CreateTranslation(0d, chartTop)))
        {
            drawChart(surface, width, chartHeight);
        }

        surface.DrawLine(
            new ImmutablePen(new ImmutableSolidColorBrush(CardBorder), 1d),
            new Point(PadX, footerLineY),
            new Point(width - PadX, footerLineY));

        if (footer.Left is { } left)
        {
            surface.DrawText(left, new Point(PadX, footerTextTop));
        }

        if (footer.Right is { } right)
        {
            var rightY = footer.TwoLines ? footerTextTop + 18d : footerTextTop;
            surface.DrawText(right, new Point(width - PadX - right.Width, rightY));
        }

        return PptxExporter.Build(surface, info, width, chartTop, chartHeight);
    }

    /// <summary>Renders the chart into a self-contained HTML report (inline SVG plus KPI cards and group chips).</summary>
    public static string BuildHtml(
        FontFamily fontFamily,
        ChartExportInfo info,
        double width,
        double chartHeight,
        Action<IChartSurface, double, double> drawChart)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(drawChart);

        // The HTML shell already renders the header, KPI cards and footer as markup, so the inline SVG is chart-only.
        var svg = BuildChartOnlySvg(width, chartHeight, drawChart);
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html>\n<html lang=\"zh-CN\">\n<head>\n<meta charset=\"utf-8\">\n");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
        sb.Append("<title>").Append(Html(info.Title)).Append("</title>\n");
        sb.Append("<style>\n").Append(HtmlStyles).Append("</style>\n</head>\n<body>\n<main class=\"page\">\n");

        if (!string.IsNullOrWhiteSpace(info.Eyebrow))
        {
            sb.Append("  <div class=\"eyebrow\">").Append(Html(info.Eyebrow)).Append("</div>\n");
        }

        sb.Append("  <h1>").Append(Html(info.Title)).Append("</h1>\n");
        if (!string.IsNullOrWhiteSpace(info.Subtitle))
        {
            sb.Append("  <p class=\"subtitle\">").Append(Html(info.Subtitle)).Append("</p>\n");
        }

        if (info.Metrics.Count > 0)
        {
            sb.Append("  <section class=\"metrics\">\n");
            foreach (var metric in info.Metrics)
            {
                sb.Append("    <div class=\"metric\">\n");
                sb.Append("      <div class=\"metric-label\">").Append(Html(metric.Label)).Append("</div>\n");
                sb.Append("      <div class=\"metric-value\">").Append(Html(metric.Value));
                if (!string.IsNullOrWhiteSpace(metric.Unit))
                {
                    sb.Append("<span class=\"metric-unit\">").Append(Html(metric.Unit)).Append("</span>");
                }

                sb.Append("</div>\n");
                if (!string.IsNullOrWhiteSpace(metric.Caption))
                {
                    sb.Append("      <div class=\"metric-caption\">").Append(Html(metric.Caption)).Append("</div>\n");
                }

                sb.Append("    </div>\n");
            }

            sb.Append("  </section>\n");
        }

        if (info.GroupNotes.Count > 0)
        {
            sb.Append("  <section class=\"groups\">\n");
            foreach (var note in info.GroupNotes)
            {
                var dot = string.IsNullOrWhiteSpace(note.Color) ? "#64748B" : note.Color!;
                sb.Append("    <div class=\"group-chip\"><span class=\"group-dot\" style=\"background:")
                    .Append(Html(dot))
                    .Append("\"></span><div><div class=\"group-name\">")
                    .Append(Html(note.Label))
                    .Append("</div><div class=\"group-detail\">")
                    .Append(Html(note.Detail))
                    .Append("</div></div></div>\n");
            }

            sb.Append("  </section>\n");
        }

        sb.Append("  <section class=\"chart-card\">\n").Append(svg).Append("\n  </section>\n");

        if (!string.IsNullOrWhiteSpace(info.Footer) || !string.IsNullOrWhiteSpace(info.Source))
        {
            sb.Append("  <footer class=\"foot\">\n    <span>").Append(Html(info.Footer ?? string.Empty)).Append("</span>\n");
            sb.Append("    <span>").Append(Html(info.Source ?? string.Empty)).Append("</span>\n  </footer>\n");
        }

        sb.Append("  <div class=\"generated\">临床统计图表工作台 · 导出于 ")
            .Append(info.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))
            .Append("</div>\n</main>\n</body>\n</html>\n");
        return sb.ToString();
    }

    private const string HtmlStyles = """
        :root { color-scheme: light; }
        * { box-sizing: border-box; }
        body {
          margin: 0; background: #F4F7FB; color: #0F172A;
          font-family: Inter, "Microsoft YaHei UI", "PingFang SC", "Noto Sans CJK SC", "Segoe UI", sans-serif;
          -webkit-font-smoothing: antialiased;
        }
        .page { max-width: 1240px; margin: 0 auto; padding: 30px 24px 40px; }
        .eyebrow { color: #2563EB; font-size: 12px; font-weight: 600; letter-spacing: .04em; }
        h1 { font-size: 26px; line-height: 1.3; margin: 6px 0 4px; font-weight: 600; }
        .subtitle { color: #64748B; font-size: 13.5px; margin: 0 0 18px; line-height: 1.5; }
        .metrics { display: grid; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); gap: 12px; margin-bottom: 14px; }
        .metric { background: #FFFFFF; border: 1px solid #E2E8F0; border-radius: 14px; padding: 13px 16px; }
        .metric-label { color: #64748B; font-size: 12px; }
        .metric-value { font-size: 22px; font-weight: 600; line-height: 1.3; margin-top: 2px; }
        .metric-unit { color: #64748B; font-size: 12px; font-weight: 400; margin-left: 4px; }
        .metric-caption { color: #94A3B8; font-size: 11.5px; margin-top: 2px; }
        .groups { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 14px; }
        .group-chip { display: flex; align-items: center; gap: 8px; background: #FFFFFF; border: 1px solid #E2E8F0; border-radius: 10px; padding: 8px 12px; }
        .group-dot { width: 8px; height: 8px; border-radius: 50%; flex: 0 0 auto; }
        .group-name { font-size: 12.5px; font-weight: 600; }
        .group-detail { font-size: 11.5px; color: #64748B; margin-top: 1px; }
        .chart-card { background: #FFFFFF; border: 1px solid #E2E8F0; border-radius: 16px; padding: 12px; overflow-x: auto; }
        .chart-card svg { display: block; width: 100%; height: auto; min-width: 720px; }
        .foot { display: flex; justify-content: space-between; gap: 16px; flex-wrap: wrap; color: #94A3B8; font-size: 12px; margin-top: 14px; }
        .generated { color: #94A3B8; font-size: 11.5px; text-align: right; margin-top: 8px; }
        @media print {
          body { background: #FFFFFF; }
          .page { max-width: none; padding: 12px; }
          .chart-card { border: none; padding: 0; }
        }
        """;

    private static string BuildChartOnlySvg(double width, double chartHeight, Action<IChartSurface, double, double> drawChart)
    {
        var surface = new SvgChartSurface(width, chartHeight);
        surface.DrawRectangle(
            new ImmutableSolidColorBrush(Colors.White),
            null,
            new RoundedRect(new Rect(0d, 0d, width, chartHeight)));
        drawChart(surface, width, chartHeight);
        return surface.Build();
    }

    private static HeaderLayout LayoutHeader(FontFamily family, ChartExportInfo info, double width)
    {
        var texts = new List<HeaderText>();
        var cards = new List<MetricCardLayout>();
        var y = PadTop;

        if (!string.IsNullOrWhiteSpace(info.Eyebrow))
        {
            var eyebrow = ChartTextFactory.Create(family, info.Eyebrow, 11.5, Accent, FontWeight.SemiBold);
            texts.Add(new HeaderText(eyebrow, PadX, y));
            y += eyebrow.Height + 4d;
        }

        var title = ChartTextFactory.Create(family, info.Title, 22d, TextPrimary, FontWeight.SemiBold);
        texts.Add(new HeaderText(title, PadX, y));
        y += title.Height + 4d;

        if (!string.IsNullOrWhiteSpace(info.Subtitle))
        {
            var subtitle = ChartTextFactory.Create(family, info.Subtitle, 12.5, TextSecondary);
            texts.Add(new HeaderText(subtitle, PadX, y));
            y += subtitle.Height + 12d;
        }

        if (info.Metrics.Count > 0)
        {
            var count = info.Metrics.Count;
            var cardWidth = Math.Max(120d, (width - PadX * 2d - MetricGap * (count - 1)) / count);
            for (var i = 0; i < count; i++)
            {
                var metric = info.Metrics[i];
                var label = ChartTextFactory.Create(family, metric.Label, 11d, TextSecondary);
                var value = ChartTextFactory.Create(family, metric.Value, 17d, TextPrimary, FontWeight.SemiBold);
                var unit = string.IsNullOrWhiteSpace(metric.Unit)
                    ? null
                    : ChartTextFactory.Create(family, metric.Unit!, 11.5d, TextSecondary);
                var caption = string.IsNullOrWhiteSpace(metric.Caption)
                    ? null
                    : ChartTextFactory.Create(family, metric.Caption!, 10.5d, TextTertiary);
                if (caption is not null && caption.Width > cardWidth - 28d)
                {
                    caption = null;
                }

                var x = PadX + i * (cardWidth + MetricGap);
                cards.Add(new MetricCardLayout(x, y, cardWidth, MetricHeight, label, value, unit, caption));
            }

            y += MetricHeight + 12d;
        }

        return new HeaderLayout(y, texts, cards);
    }

    private static FooterLayout LayoutFooter(FontFamily family, ChartExportInfo info, double width)
    {
        var left = string.IsNullOrWhiteSpace(info.Footer)
            ? null
            : ChartTextFactory.Create(family, info.Footer!, 11.5d, TextTertiary);
        var right = string.IsNullOrWhiteSpace(info.Source)
            ? null
            : ChartTextFactory.Create(family, info.Source!, 11.5d, TextTertiary);
        var twoLines = left is not null && right is not null && left.Width + right.Width + 24d > width - PadX * 2d;
        return new FooterLayout(left, right, twoLines, twoLines ? 38d : 20d);
    }

    private static void DrawHeader(IChartSurface surface, HeaderLayout header, double width)
    {
        foreach (var item in header.Texts)
        {
            surface.DrawText(item.Text, new Point(item.X, item.Y));
        }

        var fill = new ImmutableSolidColorBrush(CardBackground);
        var stroke = new ImmutablePen(new ImmutableSolidColorBrush(CardBorder), 1d);
        foreach (var card in header.Cards)
        {
            surface.DrawRectangle(fill, stroke, new RoundedRect(new Rect(card.X, card.Y, card.Width, card.Height), 10d));
            surface.DrawText(card.Label, new Point(card.X + 14d, card.Y + 8d));
            surface.DrawText(card.Value, new Point(card.X + 14d, card.Y + 23d));
            if (card.Unit is { } unit)
            {
                surface.DrawText(
                    unit,
                    new Point(card.X + 14d + card.Value.Width + 4d, card.Y + 23d + (card.Value.Height - unit.Height)));
            }

            if (card.Caption is { } caption)
            {
                surface.DrawText(caption, new Point(card.X + 14d, card.Y + 43d));
            }
        }
    }

    private static string Html(string text) => WebUtility.HtmlEncode(text);

    private readonly record struct HeaderText(ChartText Text, double X, double Y);

    private sealed record MetricCardLayout(
        double X,
        double Y,
        double Width,
        double Height,
        ChartText Label,
        ChartText Value,
        ChartText? Unit,
        ChartText? Caption);

    private sealed record HeaderLayout(double Bottom, List<HeaderText> Texts, List<MetricCardLayout> Cards);

    private sealed record FooterLayout(ChartText? Left, ChartText? Right, bool TwoLines, double Height);
}
