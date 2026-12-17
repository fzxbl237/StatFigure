using System.Xml.Linq;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Spider;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Charts.Tests;

public sealed class SpiderChartTests
{
    private static XptTable Adtr() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtr.xpt"));

    private static XptTable Adrs() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adrs.xpt"));

    private static SpiderPlotData Spider(string? group = null, bool withAdrs = true)
        => SpiderBuilder.Build(Adtr(), new SpiderRequest("SUMDIAM", group), withAdrs ? Adrs() : null).Data!;

    private static T WithFont<T>(T chart)
        where T : Avalonia.Controls.Control
    {
        chart.SetValue(TextElement.FontFamilyProperty, new FontFamily("Microsoft YaHei UI"));
        return chart;
    }

    private static ChartExportInfo Info() => new()
    {
        Eyebrow = "ADTR · 纵向肿瘤评估",
        Title = "靶病灶直径之和（SUMDIAM）蜘蛛图",
        Subtitle = "Sum of Diameter (mm) · PARAMCD = SUMDIAM · 按 TRTP 分组",
        Metrics =
        [
            new ChartExportMetric("受试者数", "12", "例", "当前参数下的可评估受试者"),
            new ChartExportMetric("最长随访", "1104", "天", "基线后 63 个评估点 · 每例 1–20 次"),
            new ChartExportMetric("缓解（CR + PR）", "1", "例", "CR 0 例 · PR 1 例"),
            new ChartExportMetric("中位最佳变化", "+4.65%", null, "范围 -56.69% – +48.70%"),
        ],
        GroupNotes =
        [
            new ChartExportGroupNote("PR 部分缓解", "1 例 · 8.3%", "#059669"),
            new ChartExportGroupNote("SD 疾病稳定", "6 例 · 50.0%", "#64748B"),
            new ChartExportGroupNote("PD 疾病进展", "5 例 · 41.7%", "#DC2626"),
        ],
        Footer = "悬停折线或节点查看受试者评估明细；虚线为 RECIST 阈值（-30% / +20%）。",
        Source = "数据源 ADTR · 按 TRTP 分组 · 12 例受试者 · 缓解来源 ADRS（BESTRESP，11/12 例）",
        GeneratedAt = new DateTime(2026, 12, 16, 14, 20, 0),
    };

    [Fact]
    public void SpiderChart_ExportSvg_RendersLegendThresholdsAxesAndTrajectories()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new SpiderChart { Data = Spider() });

        var svg = chart.ExportSvg(Info(), 1200d, 520d);

        var doc = XDocument.Parse(svg);
        Assert.Equal("svg", doc.Root!.Name.LocalName);
        Assert.Equal("http://www.w3.org/2000/svg", doc.Root.Name.NamespaceName);
        Assert.Contains(">靶病灶直径之和（SUMDIAM）蜘蛛图</text>", svg);
        Assert.Contains(">中位最佳变化</text>", svg);
        Assert.Contains(">+4.65%</text>", svg);
        Assert.Contains(">PR 部分缓解 1</text>", svg);
        Assert.Contains(">SD 疾病稳定 6</text>", svg);
        Assert.Contains(">PD 疾病进展 5</text>", svg);
        Assert.Contains(">RECIST 阈值 -30% / +20%</text>", svg);
        Assert.Contains(">相对基线变化（%）</text>", svg);
        Assert.Contains(">研究日（天）</text>", svg);
        Assert.Contains(">-30%</text>", svg);
        Assert.Contains(">+20%</text>", svg);
        Assert.Contains(">200</text>", svg);
        Assert.Contains(">1200</text>", svg);
        Assert.Contains("stroke=\"#059669\"", svg);
        Assert.Contains("stroke=\"#64748B\"", svg);
        Assert.Contains("stroke=\"#DC2626\"", svg);
        Assert.Contains("fill=\"#059669\"", svg);
        Assert.Contains("fill=\"#64748B\"", svg);
        Assert.Contains("fill=\"#DC2626\"", svg);
        Assert.Contains("stroke-dasharray=\"4 4\"", svg);
        Assert.DoesNotContain("<script", svg);
        Assert.True(svg.Length > 10_000);
    }

    [Fact]
    public void SpiderChart_ExportSvg_WithoutThresholdsHidesThresholdKeyLinesAndPills()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new SpiderChart { Data = Spider(), ShowThresholds = false });

        var svg = chart.ExportSvg(Info(), 1200d, 520d);

        XDocument.Parse(svg);
        Assert.DoesNotContain(">RECIST 阈值 -30% / +20%</text>", svg);
        Assert.DoesNotContain(">-30%</text>", svg);
        Assert.DoesNotContain(">+20%</text>", svg);
        Assert.DoesNotContain("stroke-dasharray", svg);
        Assert.Contains(">PR 部分缓解 1</text>", svg);
    }

    [Fact]
    public void SpiderChart_ExportHtml_EmbedsResponseChipsAndChartOnlySvg()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new SpiderChart { Data = Spider() });

        var html = chart.ExportHtml(Info(), 1200d, 520d);

        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("<h1>靶病灶直径之和（SUMDIAM）蜘蛛图</h1>", html);
        Assert.Contains("<div class=\"group-name\">PR 部分缓解</div>", html);
        Assert.Contains("<span class=\"group-dot\" style=\"background:#059669\"></span>", html);
        Assert.Contains("1 例 &#183; 8.3%", html);
        Assert.Contains("<div class=\"metric-value\">+4.65%</div>", html);
        Assert.Contains("临床统计图表工作台 · 导出于 2026-12-16 14:20", html);

        var svgStart = html.IndexOf("<svg", StringComparison.Ordinal);
        var svgEnd = html.IndexOf("</svg>", svgStart, StringComparison.Ordinal);
        var chartSvg = html[svgStart..(svgEnd + "</svg>".Length)];
        Assert.Contains("PR 部分缓解 1", chartSvg);
        Assert.Contains("RECIST 阈值 -30% / +20%", chartSvg);
        Assert.Contains("stroke=\"#64748B\"", chartSvg);
        Assert.DoesNotContain("靶病灶直径之和（SUMDIAM）蜘蛛图", chartSvg);
        Assert.DoesNotContain("class=\"metrics\"", chartSvg);
        Assert.DoesNotContain("<script", chartSvg);
        XDocument.Parse(chartSvg);
    }

    [Fact]
    public void SpiderChart_ExportSvg_FilteredGroupRefitsAxesAndOnlyDrawsSelectedGroup()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new SpiderChart { Data = Spider("200 mg BID") });

        var svg = chart.ExportSvg(Info(), 1200d, 520d);

        XDocument.Parse(svg);
        Assert.Contains(">SD 疾病稳定 3</text>", svg);
        Assert.DoesNotContain(">PR 部分缓解", svg);
        Assert.DoesNotContain(">PD 疾病进展", svg);
        Assert.Contains("fill=\"#64748B\"", svg);
        Assert.Contains(">500</text>", svg);
        Assert.DoesNotContain(">1200</text>", svg);
    }

    [Fact]
    public void SpiderChart_Export_WithoutDataFallsBackToEmptyState()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new SpiderChart());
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
    public void SpiderChart_Export_IsDeterministicAndKeepsData()
    {
        AvaloniaTestHost.EnsureInitialized();
        var data = Spider();
        var chart = WithFont(new SpiderChart { Data = data });

        var first = chart.ExportSvg(Info(), 1200d, 520d);
        var second = chart.ExportSvg(Info(), 1200d, 520d);

        Assert.Same(data, chart.Data);
        Assert.Equal(first, second);
    }
}
