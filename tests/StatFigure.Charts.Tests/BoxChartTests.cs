using System.Xml.Linq;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Box;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Charts.Tests;

public sealed class BoxChartTests
{
    private static XptTable Adtte() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtte.xpt"));

    private static XptTable Adtr() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtr.xpt"));

    private static BoxPlotData Box(string code = "SUMDIAM", bool baselineOnly = false, XptTable? table = null)
        => BoxBuilder.Build(table ?? Adtr(), new BoxPlotRequest(code, baselineOnly)).Data!;

    private static T WithFont<T>(T chart)
        where T : Avalonia.Controls.Control
    {
        chart.SetValue(TextElement.FontFamilyProperty, new FontFamily("Microsoft YaHei UI"));
        return chart;
    }

    private static int CountEllipses(string svg)
        => XDocument.Parse(svg).Descendants().Count(e => e.Name.LocalName == "ellipse");

    private static ChartExportInfo Info() => new()
    {
        Eyebrow = "ADTR · 连续变量分布",
        Title = "靶病灶直径之和（SUMDIAM）箱线图",
        Subtitle = "Sum of Diameter (mm) · PARAMCD = SUMDIAM · 按 TRTP 分组",
        Metrics =
        [
            new ChartExportMetric("受试者数", "12", "例", "3 个治疗组"),
            new ChartExportMetric("观察记录", "75", "条", "中位每组 25 条"),
            new ChartExportMetric("离群值", "9", "个", "超出 1.5 × IQR 须线"),
            new ChartExportMetric("合并中位数", "20.7", "mm", "Q1–Q3 14.7–23.3"),
        ],
        GroupNotes =
        [
            new ChartExportGroupNote("150 mg QD", "25 条 · 3 例", "#2563EB"),
            new ChartExportGroupNote("150 mg BID", "34 条 · 6 例", "#0D9488"),
            new ChartExportGroupNote("200 mg BID", "16 条 · 3 例", "#F59E0B"),
        ],
        Footer = "箱体为 Q1–Q3，中线为中位数，须线延伸至 1.5 × IQR 内最远观测；悬停分组查看分布明细。",
        Source = "数据源 ADTR · 按 TRTP 分组 · 12 例受试者",
        GeneratedAt = new DateTime(2026, 12, 16, 14, 20, 0),
    };

    [Fact]
    public void BoxChart_ExportSvg_RendersBoxesWhiskersPointsAxisAndGroupLabels()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new BoxChart { Data = Box() });

        var svg = chart.ExportSvg(Info(), 1200d, 460d);

        var doc = XDocument.Parse(svg);
        Assert.Equal("svg", doc.Root!.Name.LocalName);
        Assert.Equal("http://www.w3.org/2000/svg", doc.Root.Name.NamespaceName);
        Assert.Contains(">靶病灶直径之和（SUMDIAM）箱线图</text>", svg);
        Assert.Contains(">合并中位数</text>", svg);
        Assert.Contains(">20.7</text>", svg);
        Assert.Contains(">Sum of Diameter (mm)</text>", svg);
        Assert.Contains(">0</text>", svg);
        Assert.Contains(">50</text>", svg);
        Assert.Contains(">100</text>", svg);
        Assert.Contains(">150</text>", svg);
        Assert.Contains(">200</text>", svg);
        Assert.Contains(">150 mg QD</text>", svg);
        Assert.Contains(">150 mg BID</text>", svg);
        Assert.Contains(">200 mg BID</text>", svg);
        Assert.Contains(">n = 25 · 3 例</text>", svg);
        Assert.Contains(">n = 34 · 6 例</text>", svg);
        Assert.Contains(">n = 16 · 3 例</text>", svg);
        Assert.Contains("stroke=\"#2563EB\"", svg);
        Assert.Contains("stroke=\"#0D9488\"", svg);
        Assert.Contains("stroke=\"#F59E0B\"", svg);
        Assert.Contains("fill=\"#2563EB\"", svg);
        Assert.DoesNotContain("<script", svg);
        Assert.True(svg.Length > 10_000);
    }

    [Fact]
    public void BoxChart_ExportSvg_TogglesControlObservationPointsAndMeanMarkers()
    {
        AvaloniaTestHost.EnsureInitialized();
        var data = Box();
        var info = Info();

        var withAll = CountEllipses(WithFont(new BoxChart { Data = data }).ExportSvg(info, 1200d, 460d));
        var withoutPoints = CountEllipses(WithFont(new BoxChart { Data = data, ShowPoints = false }).ExportSvg(info, 1200d, 460d));
        var outliersOnly = CountEllipses(WithFont(new BoxChart { Data = data, ShowPoints = false, ShowMean = false }).ExportSvg(info, 1200d, 460d));

        Assert.Equal(75 + 3, withAll);
        Assert.Equal(9 + 3, withoutPoints);
        Assert.Equal(9, outliersOnly);
    }

    [Fact]
    public void BoxChart_ExportSvg_AdtteOs_UsesOverallSurvivalAxisAndEqualCounts()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new BoxChart { Data = Box("OS", table: Adtte()) });

        var svg = chart.ExportSvg(Info(), 1200d, 460d);

        XDocument.Parse(svg);
        Assert.Contains(">Overall Survival (months)</text>", svg);
        Assert.Contains(">0</text>", svg);
        Assert.Contains(">10</text>", svg);
        Assert.Contains(">20</text>", svg);
        Assert.Contains(">30</text>", svg);
        Assert.Contains(">40</text>", svg);
        Assert.Contains(">150 mg QD</text>", svg);
        Assert.Contains(">150 mg BID</text>", svg);
        Assert.Contains(">200 mg BID</text>", svg);
        Assert.Contains(">n = 3</text>", svg);
        Assert.DoesNotContain(">n = 25", svg);
    }

    [Fact]
    public void BoxChart_ExportSvg_BaselineOnly_RefitsAxisAndCounts()
    {
        AvaloniaTestHost.EnsureInitialized();
        var data = Box("SUMDIAM", baselineOnly: true);
        var chart = WithFont(new BoxChart { Data = data });

        var svg = chart.ExportSvg(Info(), 1200d, 460d);

        XDocument.Parse(svg);
        Assert.Contains(">150</text>", svg);
        Assert.DoesNotContain(">200</text>", svg);
        Assert.Contains(">n = 6</text>", svg);
        Assert.DoesNotContain("n = 25", svg);
        Assert.DoesNotContain("n = 34", svg);
    }

    [Fact]
    public void BoxChart_ExportHtml_EmbedsGroupChipsAndChartOnlySvg()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new BoxChart { Data = Box() });

        var html = chart.ExportHtml(Info(), 1200d, 460d);

        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("<h1>靶病灶直径之和（SUMDIAM）箱线图</h1>", html);
        Assert.Contains("<div class=\"metric-value\">20.7<span class=\"metric-unit\">mm</span></div>", html);
        Assert.Contains("<div class=\"group-name\">150 mg BID</div>", html);
        Assert.Contains("<span class=\"group-dot\" style=\"background:#0D9488\"></span>", html);
        Assert.Contains("34 条 &#183; 6 例", html);
        Assert.Contains("临床统计图表工作台 · 导出于 2026-12-16 14:20", html);

        var svgStart = html.IndexOf("<svg", StringComparison.Ordinal);
        var svgEnd = html.IndexOf("</svg>", svgStart, StringComparison.Ordinal);
        var chartSvg = html[svgStart..(svgEnd + "</svg>".Length)];
        Assert.Contains("Sum of Diameter (mm)", chartSvg);
        Assert.Contains("150 mg QD", chartSvg);
        Assert.Contains("n = 25 · 3 例", chartSvg);
        Assert.DoesNotContain("靶病灶直径之和（SUMDIAM）箱线图", chartSvg);
        Assert.DoesNotContain("class=\"metrics\"", chartSvg);
        Assert.DoesNotContain("<script", chartSvg);
        XDocument.Parse(chartSvg);
    }

    [Fact]
    public void BoxChart_Export_WithoutDataFallsBackToEmptyState()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new BoxChart());
        var info = new ChartExportInfo { Title = "空状态", GeneratedAt = new DateTime(2026, 12, 16, 14, 20, 0) };

        var svg = chart.ExportSvg(info, 800d, 360d);
        var html = chart.ExportHtml(info, 800d, 360d);

        Assert.Contains("暂无可展示的数据", svg);
        Assert.Contains("暂无可展示的数据", html);
        Assert.DoesNotContain("<script", svg);
        Assert.DoesNotContain("<script", html);
        XDocument.Parse(svg);
    }

    [Fact]
    public void BoxChart_Export_IsDeterministicAndKeepsData()
    {
        AvaloniaTestHost.EnsureInitialized();
        var data = Box();
        var chart = WithFont(new BoxChart { Data = data });

        var first = chart.ExportSvg(Info(), 1200d, 460d);
        var second = chart.ExportSvg(Info(), 1200d, 460d);

        Assert.Same(data, chart.Data);
        Assert.Equal(first, second);
    }
}
