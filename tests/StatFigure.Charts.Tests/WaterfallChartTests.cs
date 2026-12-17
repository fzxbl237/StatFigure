using System.Xml.Linq;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Waterfall;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Charts.Tests;

public sealed class WaterfallChartTests
{
    private static XptTable Adtr() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtr.xpt"));

    private static XptTable Adrs() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adrs.xpt"));

    private static WaterfallPlotData Waterfall(bool withAdrs = true)
        => WaterfallBuilder.Build(Adtr(), new WaterfallRequest("SUMDIAM"), withAdrs ? Adrs() : null).Data!;

    private static T WithFont<T>(T chart)
        where T : Avalonia.Controls.Control
    {
        chart.SetValue(TextElement.FontFamilyProperty, new FontFamily("Microsoft YaHei UI"));
        return chart;
    }

    private static ChartExportInfo Info() => new()
    {
        Eyebrow = "ADTR · 肿瘤病灶评估",
        Title = "靶病灶直径之和（SUMDIAM）瀑布图",
        Subtitle = "Sum of Diameter (mm) · PARAMCD = SUMDIAM · 按 TRTP 分组",
        Metrics =
        [
            new ChartExportMetric("受试者数", "12", "例", "当前参数下的可评估受试者"),
            new ChartExportMetric("缓解（CR + PR）", "1", "例", "CR 0 例 · PR 1 例"),
            new ChartExportMetric("疾病控制（CR + PR + SD）", "7", "例", "疾病控制率 58.3%"),
            new ChartExportMetric("中位最佳变化", "+4.65%", null, "范围 -56.69% – +48.70%"),
        ],
        GroupNotes =
        [
            new ChartExportGroupNote("PR 部分缓解", "1 例 · 8.3%", "#059669"),
            new ChartExportGroupNote("SD 疾病稳定", "6 例 · 50.0%", "#64748B"),
            new ChartExportGroupNote("PD 疾病进展", "5 例 · 41.7%", "#DC2626"),
        ],
        Footer = "悬停条形查看最佳变化与缓解评估明细；虚线为 RECIST 阈值（-30% / +20%）。",
        Source = "数据源 ADTR · 按 TRTP 分组 · 12 例受试者 · 缓解来源 ADRS（BESTRESP，11/12 例）",
        GeneratedAt = new DateTime(2026, 12, 16, 14, 20, 0),
    };

    [Fact]
    public void WaterfallChart_ExportSvg_RendersLegendThresholdsBarsAndLabels()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new WaterfallChart { Data = Waterfall() });

        var svg = chart.ExportSvg(Info(), 1200d, 520d);

        var doc = XDocument.Parse(svg);
        Assert.Equal("svg", doc.Root!.Name.LocalName);
        Assert.Equal("http://www.w3.org/2000/svg", doc.Root.Name.NamespaceName);
        Assert.Contains(">靶病灶直径之和（SUMDIAM）瀑布图</text>", svg);
        Assert.Contains(">中位最佳变化</text>", svg);
        Assert.Contains(">+4.65%</text>", svg);
        Assert.Contains(">PR 部分缓解 1</text>", svg);
        Assert.Contains(">SD 疾病稳定 6</text>", svg);
        Assert.Contains(">PD 疾病进展 5</text>", svg);
        Assert.Contains(">RECIST 阈值 -30% / +20%</text>", svg);
        Assert.Contains(">相对基线变化（%）</text>", svg);
        Assert.Contains(">受试者（按最佳变化百分比降序）</text>", svg);
        Assert.Contains(">-30%</text>", svg);
        Assert.Contains(">+20%</text>", svg);
        Assert.Contains(">+48.7%</text>", svg);
        Assert.Contains(">-56.7%</text>", svg);
        Assert.Contains(">01008</text>", svg);
        Assert.Contains(">01001</text>", svg);
        Assert.Contains("fill=\"#059669\"", svg);
        Assert.Contains("fill=\"#64748B\"", svg);
        Assert.Contains("fill=\"#DC2626\"", svg);
        Assert.Contains("stroke-dasharray=\"4 4\"", svg);
        Assert.DoesNotContain("<script", svg);
        Assert.True(svg.Length > 10_000);
    }

    [Fact]
    public void WaterfallChart_ExportSvg_WithoutThresholdsHidesThresholdKeyAndLines()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new WaterfallChart { Data = Waterfall(), ShowThresholds = false });

        var svg = chart.ExportSvg(Info(), 1200d, 520d);

        XDocument.Parse(svg);
        Assert.DoesNotContain(">RECIST 阈值 -30% / +20%</text>", svg);
        Assert.DoesNotContain(">-30%</text>", svg);
        Assert.DoesNotContain(">+20%</text>", svg);
        Assert.DoesNotContain("stroke-dasharray", svg);
        Assert.Contains(">PR 部分缓解 1</text>", svg);
    }

    [Fact]
    public void WaterfallChart_ExportHtml_EmbedsResponseChipsAndChartOnlySvg()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new WaterfallChart { Data = Waterfall() });

        var html = chart.ExportHtml(Info(), 1200d, 520d);

        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("<h1>靶病灶直径之和（SUMDIAM）瀑布图</h1>", html);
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
        Assert.Contains("01008", chartSvg);
        Assert.DoesNotContain("靶病灶直径之和（SUMDIAM）瀑布图", chartSvg);
        Assert.DoesNotContain("class=\"metrics\"", chartSvg);
        Assert.DoesNotContain("<script", chartSvg);
        XDocument.Parse(chartSvg);
    }

    [Fact]
    public void WaterfallChart_Export_WithoutDataFallsBackToEmptyState()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new WaterfallChart());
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
    public void WaterfallChart_Export_DoesNotMutateChartDataOrHoverState()
    {
        AvaloniaTestHost.EnsureInitialized();
        var data = Waterfall();
        var chart = WithFont(new WaterfallChart { Data = data });

        var first = chart.ExportSvg(Info(), 1200d, 520d);
        var second = chart.ExportSvg(Info(), 1200d, 520d);

        Assert.Same(data, chart.Data);
        Assert.Equal(first, second);
    }
}
