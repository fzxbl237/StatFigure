using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using StatFigure.Charts.Rendering;
using Xunit;

namespace StatFigure.Charts.Tests;

public sealed class ChartExporterTests
{
    private static readonly FontFamily TestFont = new("Microsoft YaHei UI");

    private static ChartExportInfo SampleInfo(DateTime generatedAt) => new()
    {
        Eyebrow = "ADTTE · 时间至事件分析",
        Title = "总体生存期（OS）泳池图",
        Subtitle = "Overall Survival (months) · PARAMCD = OS · 按 TRTP 分组",
        Metrics =
        [
            new ChartExportMetric("受试者数", "11", "例", "当前参数下的全部受试者"),
            new ChartExportMetric("事件数", "6", "例", "发生终点事件（CNSR = 0）"),
            new ChartExportMetric("中位持续时间", "20.07", "个月", "范围 1.91 – 37.03 个月"),
        ],
        GroupNotes =
        [
            new ChartExportGroupNote("150 mg QD", "n=3 · 事件 3 · 中位生存期 11.37 个月", "#2563EB"),
            new ChartExportGroupNote("150 mg BID", "n=5 · 事件 2 · 中位生存期 31.47 个月", "#0D9488"),
        ],
        Footer = "悬停查看受试者详情。",
        Source = "数据源 ADTTE · 按 TRTP 分组 · 11 例受试者",
        GeneratedAt = generatedAt,
    };

    private static void DrawProbeChart(IChartSurface surface, double width, double height)
    {
        surface.DrawLine(new ImmutablePen(Brushes.Black, 1d), new Point(0d, 0d), new Point(40d, 20d));
        var text = ChartTextFactory.Create(TestFont, "CHART-PROBE-MARKER", 10d, Colors.Black);
        surface.DrawText(text, new Point(12d, 34d));
    }

    [Fact]
    public void BuildSvg_ContainsHeaderMetricsFooterAndTransformedChart()
    {
        AvaloniaTestHost.EnsureInitialized();
        var svg = ChartExporter.BuildSvg(
            TestFont,
            SampleInfo(new DateTime(2026, 12, 16, 13, 12, 0)),
            1000d,
            420d,
            DrawProbeChart);

        Assert.StartsWith("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1000\" height=\"", svg);
        Assert.Contains("viewBox=\"0 0 1000 ", svg);
        Assert.Contains(">ADTTE · 时间至事件分析</text>", svg);
        Assert.Contains(">总体生存期（OS）泳池图</text>", svg);
        Assert.Contains(">Overall Survival (months) · PARAMCD = OS · 按 TRTP 分组</text>", svg);
        Assert.Contains(">受试者数</text>", svg);
        Assert.Contains(">11</text>", svg);
        Assert.Contains(">例</text>", svg);
        Assert.Contains(">当前参数下的全部受试者</text>", svg);
        Assert.Contains(">中位持续时间</text>", svg);
        Assert.Contains(">20.07</text>", svg);
        Assert.Contains(">个月</text>", svg);
        Assert.Contains(">范围 1.91 – 37.03 个月</text>", svg);
        Assert.Contains(">悬停查看受试者详情。</text>", svg);
        Assert.Contains(">数据源 ADTTE · 按 TRTP 分组 · 11 例受试者</text>", svg);
        Assert.Contains(">CHART-PROBE-MARKER</text>", svg);
        Assert.Contains("<g transform=\"matrix(1 0 0 1 0 ", svg);
        Assert.Contains("<line x1=\"0\" y1=\"0\" x2=\"40\" y2=\"20\"", svg);
        Assert.Contains("fill=\"#F8FAFC\"", svg);
    }

    [Fact]
    public void BuildSvg_OmitsMetricCaptionThatDoesNotFitCard()
    {
        AvaloniaTestHost.EnsureInitialized();
        var info = new ChartExportInfo
        {
            Title = "T",
            Metrics =
            [
                new ChartExportMetric("受试者数", "11", "例", "短说明"),
                new ChartExportMetric("事件数", "6", "例", new string('长', 120)),
            ],
            GeneratedAt = new DateTime(2026, 12, 16, 13, 12, 0),
        };

        var svg = ChartExporter.BuildSvg(TestFont, info, 600d, 200d, DrawProbeChart);

        Assert.Contains(">短说明</text>", svg);
        Assert.DoesNotContain(new string('长', 120), svg);
    }

    [Fact]
    public void BuildSvg_WithoutMetricsSkipsCards()
    {
        AvaloniaTestHost.EnsureInitialized();
        var info = new ChartExportInfo
        {
            Title = "无指标图表",
            GeneratedAt = new DateTime(2026, 12, 16, 13, 12, 0),
        };

        var svg = ChartExporter.BuildSvg(TestFont, info, 640d, 200d, DrawProbeChart);

        Assert.Contains(">无指标图表</text>", svg);
        Assert.DoesNotContain("fill=\"#F8FAFC\"", svg);
        Assert.Contains(">CHART-PROBE-MARKER</text>", svg);
    }

    [Fact]
    public void BuildHtml_IsSelfContainedReportWithChartOnlySvg()
    {
        AvaloniaTestHost.EnsureInitialized();
        var info = SampleInfo(new DateTime(2026, 12, 16, 13, 12, 0));

        var html = ChartExporter.BuildHtml(TestFont, info, 1000d, 420d, DrawProbeChart);

        Assert.StartsWith("<!DOCTYPE html>\n<html lang=\"zh-CN\">", html);
        Assert.Contains("<meta charset=\"utf-8\">", html);
        Assert.Contains("<title>总体生存期（OS）泳池图</title>", html);
        Assert.Contains("<style>", html);
        Assert.Contains("<h1>总体生存期（OS）泳池图</h1>", html);
        Assert.Contains("<div class=\"eyebrow\">ADTTE &#183; 时间至事件分析</div>", html);
        Assert.Contains("<div class=\"metric-label\">受试者数</div>", html);
        Assert.Contains("<div class=\"metric-value\">11<span class=\"metric-unit\">例</span></div>", html);
        Assert.Contains("<div class=\"metric-caption\">当前参数下的全部受试者</div>", html);
        Assert.Contains("<div class=\"group-name\">150 mg QD</div>", html);
        Assert.Contains("<span class=\"group-dot\" style=\"background:#2563EB\"></span>", html);
        Assert.Contains("<footer class=\"foot\">", html);
        Assert.Contains("<span>悬停查看受试者详情。</span>", html);
        Assert.Contains("<span>数据源 ADTTE &#183; 按 TRTP 分组 &#183; 11 例受试者</span>", html);
        Assert.Contains("临床统计图表工作台 · 导出于 2026-12-16 13:12", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<link", html);
        Assert.DoesNotContain("src=", html);

        // The inline SVG inside the chart card must be chart-only: the report shell already renders the header.
        var cardStart = html.IndexOf("<section class=\"chart-card\">", StringComparison.Ordinal);
        var svgStart = html.IndexOf("<svg", cardStart, StringComparison.Ordinal);
        var svgEnd = html.IndexOf("</svg>", svgStart, StringComparison.Ordinal);
        var chartSvg = html[svgStart..(svgEnd + "</svg>".Length)];
        Assert.Contains("CHART-PROBE-MARKER", chartSvg);
        Assert.Contains("width=\"1000\" height=\"420\" viewBox=\"0 0 1000 420\"", chartSvg);
        Assert.DoesNotContain("总体生存期（OS）泳池图", chartSvg);
        Assert.DoesNotContain("受试者数", chartSvg);
        Assert.DoesNotContain("悬停查看受试者详情", chartSvg);
    }

    [Fact]
    public void BuildHtml_EncodesMarkupInMetadata()
    {
        AvaloniaTestHost.EnsureInitialized();
        var info = new ChartExportInfo
        {
            Title = "A <B> & \"C\"",
            Subtitle = "<script>alert(1)</script>",
            Metrics = [new ChartExportMetric("<b>L</b>", "1 & 2", "<i>u</i>", "c < d")],
            GroupNotes = [new ChartExportGroupNote("G & H", "x < y", "#123456")],
            Footer = "f > g",
            Source = "s \" q",
            GeneratedAt = new DateTime(2026, 12, 16, 13, 12, 0),
        };

        var html = ChartExporter.BuildHtml(TestFont, info, 800d, 200d, DrawProbeChart);

        Assert.Contains("<title>A &lt;B&gt; &amp; &quot;C&quot;</title>", html);
        Assert.Contains("<h1>A &lt;B&gt; &amp; &quot;C&quot;</h1>", html);
        Assert.Contains("<p class=\"subtitle\">&lt;script&gt;alert(1)&lt;/script&gt;</p>", html);
        Assert.Contains("<div class=\"metric-label\">&lt;b&gt;L&lt;/b&gt;</div>", html);
        Assert.Contains("<div class=\"metric-value\">1 &amp; 2<span class=\"metric-unit\">&lt;i&gt;u&lt;/i&gt;</span></div>", html);
        Assert.Contains("<div class=\"metric-caption\">c &lt; d</div>", html);
        Assert.Contains("<div class=\"group-name\">G &amp; H</div>", html);
        Assert.Contains("<div class=\"group-detail\">x &lt; y</div>", html);
        Assert.Contains("<span>f &gt; g</span>", html);
        Assert.Contains("<span>s &quot; q</span>", html);
        Assert.DoesNotContain("<script>", html);
    }

    [Fact]
    public void BuildHtml_OmitsFooterWhenNoFooterOrSource()
    {
        AvaloniaTestHost.EnsureInitialized();
        var info = new ChartExportInfo { Title = "Only Title", GeneratedAt = new DateTime(2026, 1, 2, 3, 4, 0) };

        var html = ChartExporter.BuildHtml(TestFont, info, 800d, 200d, DrawProbeChart);

        Assert.DoesNotContain("<footer", html);
        Assert.DoesNotContain("class=\"metrics\"", html);
        Assert.DoesNotContain("class=\"groups\"", html);
        Assert.Contains("临床统计图表工作台 · 导出于 2026-01-02 03:04", html);
    }
}
