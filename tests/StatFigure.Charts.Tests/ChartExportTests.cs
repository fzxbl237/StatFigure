using System.Text.Json;
using System.Xml.Linq;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Km;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Charts.Tests;

public sealed class ChartExportTests
{
    private static XptTable Adtte() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtte.xpt"));

    private static XptTable Adrs() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adrs.xpt"));

    private static PoolPlotData PoolOs() => PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("OS"), Adrs()).Data!;

    private static KmPlotData KmOs() => KmBuilder.Build(Adtte(), new KmRequest("OS")).Data!;

    private static T WithFont<T>(T chart)
        where T : Avalonia.Controls.Control
    {
        chart.SetValue(TextElement.FontFamilyProperty, new FontFamily("Microsoft YaHei UI"));
        return chart;
    }

    private static ChartExportInfo PoolInfo() => new()
    {
        Eyebrow = "ADTTE · 时间至事件分析",
        Title = "总体生存期（OS）泳池图",
        Subtitle = "Overall Survival (months) · PARAMCD = OS · 按 TRTP 分组",
        Metrics =
        [
            new ChartExportMetric("受试者数", "11", "例", "当前参数下的全部受试者"),
            new ChartExportMetric("事件数", "6", "例", "发生终点事件（CNSR = 0）"),
            new ChartExportMetric("删失数", "5", "例", "删失（CNSR = 1）"),
            new ChartExportMetric("中位持续时间", "20.07", "个月", "范围 1.91 – 37.03 个月"),
        ],
        Footer = "悬停条形查看受试者详情，悬停标记查看单次缓解评估。",
        Source = "数据源 ADTTE · 按 TRTP 分组 · 11 例受试者 · 标记来源 ADRS（OVRLRESP，62 个）",
        GeneratedAt = new DateTime(2026, 12, 16, 13, 12, 0),
    };

    private static ChartExportInfo KmInfo() => new()
    {
        Eyebrow = "ADTTE · 时间至事件分析",
        Title = "总体生存期（OS）Kaplan-Meier 曲线",
        Subtitle = "Overall Survival (months) · PARAMCD = OS · 按 TRTP 分组",
        Metrics =
        [
            new ChartExportMetric("受试者数", "11", "例", "当前参数下的全部受试者"),
            new ChartExportMetric("事件数", "6", "例", "发生终点事件（CNSR = 0）"),
            new ChartExportMetric("删失数", "5", "例", "删失（CNSR = 1）"),
            new ChartExportMetric("Log-rank P 值", "0.664", null, "χ² = 0.82 · 自由度 2"),
        ],
        GroupNotes =
        [
            new ChartExportGroupNote("150 mg QD", "n=3 · 事件 3 · 删失 0 · 中位生存期 11.37 个月 · 95% CI 5.06 个月 – 未达到", "#2563EB"),
            new ChartExportGroupNote("150 mg BID", "n=5 · 事件 2 · 删失 3 · 中位生存期 31.47 个月 · 95% CI 16.30 个月 – 未达到", "#0D9488"),
            new ChartExportGroupNote("200 mg BID", "n=3 · 事件 1 · 删失 2 · 中位生存期 22.24 个月 · 95% CI 22.24 个月 – 23.52 个月", "#F59E0B"),
        ],
        Footer = "悬停曲线查看生存率与风险人数；悬停中位生存期标记查看中位值及 95% CI；+ 表示删失。",
        Source = "数据源 ADTTE · 按 TRTP 分组 · 3 个治疗组 · Log-rank P = 0.664",
        GeneratedAt = new DateTime(2026, 12, 16, 13, 12, 0),
    };

    [Fact]
    public void PoolChart_ExportSvg_RendersHeaderMetricsAndMarkedPlot()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new PoolChart { Data = PoolOs() });

        var svg = chart.ExportSvg(PoolInfo(), 1200d, 620d);

        var doc = XDocument.Parse(svg);
        Assert.Equal("svg", doc.Root!.Name.LocalName);
        Assert.Equal("http://www.w3.org/2000/svg", doc.Root.Name.NamespaceName);
        Assert.Contains(">总体生存期（OS）泳池图</text>", svg);
        Assert.Contains(">受试者数</text>", svg);
        Assert.Contains(">20.07</text>", svg);
        Assert.Contains(">150 mg QD (n=3)</text>", svg);
        Assert.Contains(">150 mg BID (n=5)</text>", svg);
        Assert.Contains(">200 mg BID (n=3)</text>", svg);
        Assert.Contains(">缓解评估</text>", svg);
        Assert.Contains(">PR 18</text>", svg);
        Assert.Contains(">SD 36</text>", svg);
        Assert.Contains(">PD 8</text>", svg);
        Assert.Contains(">01001</text>", svg);
        Assert.Contains(">持续时间（个月）</text>", svg);
        Assert.Contains(">悬停条形查看受试者详情，悬停标记查看单次缓解评估。</text>", svg);
        Assert.Contains(">数据源 ADTTE · 按 TRTP 分组 · 11 例受试者 · 标记来源 ADRS（OVRLRESP，62 个）</text>", svg);
        Assert.True(svg.Length > 10_000);
    }

    [Fact]
    public void PoolChart_ExportHtml_EmbedsChartOnlySvg()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new PoolChart { Data = PoolOs() });

        var html = chart.ExportHtml(PoolInfo(), 1200d, 620d);

        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("<h1>总体生存期（OS）泳池图</h1>", html);
        Assert.Contains("<div class=\"metric-value\">20.07<span class=\"metric-unit\">个月</span></div>", html);
        Assert.Contains("临床统计图表工作台 · 导出于 2026-12-16 13:12", html);

        var svgStart = html.IndexOf("<svg", StringComparison.Ordinal);
        var svgEnd = html.IndexOf("</svg>", svgStart, StringComparison.Ordinal);
        var chartSvg = html[svgStart..(svgEnd + "</svg>".Length)];
        Assert.Contains("PR 18", chartSvg);
        Assert.Contains("01001", chartSvg);
        Assert.DoesNotContain("总体生存期（OS）泳池图", chartSvg);
        Assert.DoesNotContain("class=\"metrics\"", chartSvg);
        XDocument.Parse(chartSvg);
    }

    [Fact]
    public void KmChart_ExportSvg_RendersHeaderMetricsMedianAndRiskTable()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new KmChart { Data = KmOs() });

        var svg = chart.ExportSvg(KmInfo(), 1200d, 560d);

        var doc = XDocument.Parse(svg);
        Assert.Equal("svg", doc.Root!.Name.LocalName);
        Assert.Contains(">总体生存期（OS）Kaplan-Meier 曲线</text>", svg);
        Assert.Contains(">Log-rank P 值</text>", svg);
        Assert.Contains(">0.664</text>", svg);
        Assert.Contains(">150 mg QD (n=3)</text>", svg);
        Assert.Contains(">mOS 11.37</text>", svg);
        Assert.Contains(">mOS 31.47</text>", svg);
        Assert.Contains(">mOS 22.24</text>", svg);
        Assert.Contains(">风险人数</text>", svg);
        Assert.Contains(">中位生存期</text>", svg);
        Assert.Contains(">95% CI</text>", svg);
        Assert.Contains(">生存率</text>", svg);
        Assert.Contains(">悬停曲线查看生存率与风险人数；悬停中位生存期标记查看中位值及 95% CI；+ 表示删失。</text>", svg);
        Assert.DoesNotContain("<script", svg);
        Assert.DoesNotContain("sf-tip-", svg);
        Assert.True(svg.Length > 10_000);
    }

    [Fact]
    public void KmChart_ExportHtml_RendersGroupChipsAndChartOnlySvg()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new KmChart { Data = KmOs() });

        var html = chart.ExportHtml(KmInfo(), 1200d, 560d);

        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("<h1>总体生存期（OS）Kaplan-Meier 曲线</h1>", html);
        Assert.Contains("<div class=\"group-name\">150 mg QD</div>", html);
        Assert.Contains("<span class=\"group-dot\" style=\"background:#2563EB\"></span>", html);
        Assert.Contains("n=5 &#183; 事件 2 &#183; 删失 3 &#183; 中位生存期 31.47 个月", html);
        Assert.Contains("临床统计图表工作台 · 导出于 2026-12-16 13:12", html);

        var svgStart = html.IndexOf("<svg", StringComparison.Ordinal);
        var svgEnd = html.IndexOf("</svg>", svgStart, StringComparison.Ordinal);
        var chartSvg = html[svgStart..(svgEnd + "</svg>".Length)];
        Assert.Contains("mOS 11.37", chartSvg);
        Assert.Contains("风险人数", chartSvg);
        Assert.DoesNotContain("总体生存期（OS）Kaplan-Meier 曲线", chartSvg);
        Assert.DoesNotContain("class=\"groups\"", chartSvg);
        XDocument.Parse(chartSvg);
    }

    [Fact]
    public void Export_WithoutDataFallsBackToEmptyState()
    {
        AvaloniaTestHost.EnsureInitialized();
        var pool = WithFont(new PoolChart());
        var km = WithFont(new KmChart());
        var info = new ChartExportInfo { Title = "空状态", GeneratedAt = new DateTime(2026, 12, 16, 13, 12, 0) };

        var poolSvg = pool.ExportSvg(info, 800d, 300d);
        var kmSvg = km.ExportSvg(info, 800d, 300d);
        var poolHtml = pool.ExportHtml(info, 800d, 300d);

        Assert.Contains("暂无可展示的数据", poolSvg);
        Assert.Contains("暂无可展示的数据", kmSvg);
        Assert.Contains("暂无可展示的数据", poolHtml);
        Assert.DoesNotContain("<script", poolSvg);
        Assert.DoesNotContain("<script", poolHtml);
        Assert.DoesNotContain("sf-tip-", poolSvg);
        XDocument.Parse(poolSvg);
        XDocument.Parse(kmSvg);
    }

    [Fact]
    public void PoolChart_ExportSvg_IncludesPreRenderedHoverLayerAndGeometry()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new PoolChart { Data = PoolOs() });

        var svg = chart.ExportSvg(PoolInfo(), 1200d, 620d);

        var doc = XDocument.Parse(svg);
        var all = doc.Descendants().ToList();
        Assert.Equal(11, all.Count(e => (string?)e.Attribute("class") == "sf-band"));
        Assert.Equal(11, all.Count(e => (string?)e.Attribute("class") == "sf-body"));
        Assert.Equal(11, all.Count(e => (string?)e.Attribute("class") == "sf-lid"));
        Assert.Equal(11, all.Count(e => (string?)e.Attribute("class") == "sf-lhv"));
        Assert.Equal(11, all.Count(e => (string?)e.Attribute("class") == "sf-vid"));
        Assert.Equal(11, all.Count(e => (string?)e.Attribute("class") == "sf-vhv"));
        Assert.Equal(62, all.Count(e => (string?)e.Attribute("class") == "sf-marker"));
        Assert.Equal(62, all.Count(e => (string?)e.Attribute("class") == "sf-m-idle"));
        Assert.Equal(62, all.Count(e => (string?)e.Attribute("class") == "sf-m-hov"));
        Assert.Equal(11, all.Count(e => (string?)e.Attribute("class") == "sf-tip-subject"));
        Assert.Equal(62, all.Count(e => (string?)e.Attribute("class") == "sf-tip-marker"));
        Assert.Single(all, e => (string?)e.Attribute("class") == "sf-ref");
        Assert.Single(all, e => e.Name.LocalName == "filter" && (string?)e.Attribute("id") == "sf-shadow");
        Assert.All(
            all.Where(e => (string?)e.Attribute("class") is "sf-band" or "sf-m-hov" or "sf-tip-subject" or "sf-tip-marker"),
            e => Assert.Equal("none", (string?)e.Attribute("display")));

        var markerTip = all.First(e => (string?)e.Attribute("class") == "sf-tip-marker");
        Assert.Equal("none", (string?)markerTip.Attribute("pointer-events"));
        Assert.Equal("url(#sf-shadow)", (string?)markerTip.Attribute("filter"));
        Assert.NotNull(markerTip.Attribute("data-sf-w"));
        Assert.NotNull(markerTip.Attribute("data-sf-h"));

        var script = all.Single(e => e.Name.LocalName == "script").Value;
        Assert.Contains("//<![CDATA[", svg);
        Assert.Contains("//]]>", svg);
        Assert.Contains(">疾病稳定</text>", svg);
        Assert.Contains(">Tumor Assessment W80</text>", svg);
        Assert.Contains(">评估访视</text>", svg);
        Assert.Contains(">缓解评估</text>", svg);

        var start = script.IndexOf("var G=", StringComparison.Ordinal) + 6;
        var end = script.IndexOf(";\nvar S=", start, StringComparison.Ordinal);
        using var geometry = JsonDocument.Parse(script[start..end]);
        Assert.Equal(11, geometry.RootElement.GetProperty("rows").GetInt32());
        Assert.Equal(1200d, geometry.RootElement.GetProperty("width").GetDouble());
        Assert.Equal(620d, geometry.RootElement.GetProperty("height").GetDouble());
        Assert.Equal(62, geometry.RootElement.GetProperty("markers").GetArrayLength());
        var firstMarker = geometry.RootElement.GetProperty("markers")[0];
        Assert.Equal(0, firstMarker.GetProperty("row").GetInt32());
        Assert.True(firstMarker.GetProperty("radius").GetDouble() > 0d);
    }

    [Fact]
    public void PoolChart_ExportHtml_EmbedsInteractiveChartScriptOnce()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new PoolChart { Data = PoolOs() });

        var html = chart.ExportHtml(PoolInfo(), 1200d, 620d);

        Assert.Equal(1, html.Split("<script", StringSplitOptions.None).Length - 1);
        Assert.Equal(1, html.Split("</script>", StringSplitOptions.None).Length - 1);
        var svgStart = html.IndexOf("<svg", StringComparison.Ordinal);
        var svgEnd = html.IndexOf("</svg>", svgStart, StringComparison.Ordinal);
        var chartSvg = html[svgStart..(svgEnd + "</svg>".Length)];
        var doc = XDocument.Parse(chartSvg);
        var all = doc.Descendants().ToList();
        Assert.Single(all, e => e.Name.LocalName == "script");
        Assert.Equal(11, all.Count(e => (string?)e.Attribute("class") == "sf-tip-subject"));
        Assert.Equal(62, all.Count(e => (string?)e.Attribute("class") == "sf-tip-marker"));
        Assert.Single(all, e => (string?)e.Attribute("class") == "sf-ref");
        Assert.Contains("pointerleave", chartSvg);
        Assert.DoesNotContain("总体生存期（OS）泳池图", chartSvg);
    }

    [Fact]
    public void PoolChart_ExportSvg_WithoutValuesAndLegendStillInteractive()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new PoolChart { Data = PoolOs(), ShowValues = false, IsLegendVisible = false });

        var svg = chart.ExportSvg(PoolInfo(), 1200d, 620d);

        var doc = XDocument.Parse(svg);
        var all = doc.Descendants().ToList();
        Assert.DoesNotContain(all, e => (string?)e.Attribute("class") is "sf-vid" or "sf-vhv");
        Assert.Equal(11, all.Count(e => (string?)e.Attribute("class") == "sf-lid"));
        Assert.Equal(62, all.Count(e => (string?)e.Attribute("class") == "sf-tip-marker"));
        Assert.Single(all, e => e.Name.LocalName == "script");
    }

    [Fact]
    public void Export_DoesNotMutateChartDataOrHoverState()
    {
        AvaloniaTestHost.EnsureInitialized();
        var data = PoolOs();
        var chart = WithFont(new PoolChart { Data = data });

        var first = chart.ExportSvg(PoolInfo(), 1200d, 620d);
        var second = chart.ExportSvg(PoolInfo(), 1200d, 620d);

        Assert.Same(data, chart.Data);
        Assert.Equal(first, second);
    }
}
