using System.Xml.Linq;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Forest;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Charts.Tests;

public sealed class ForestChartTests
{
    private static XptTable Adtte() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtte.xpt"));

    private static XptTable Adsl() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adsl.xpt"));

    private static ForestPlotData Forest(string code = "OS", string? experimental = null, string? reference = null, bool withAdsl = true)
        => ForestBuilder.Build(Adtte(), new ForestRequest(code, experimental, reference), withAdsl ? Adsl() : null).Data!;

    private static T WithFont<T>(T chart)
        where T : Avalonia.Controls.Control
    {
        chart.SetValue(TextElement.FontFamilyProperty, new FontFamily("Microsoft YaHei UI"));
        return chart;
    }

    private static ChartExportInfo Info() => new()
    {
        Eyebrow = "ADTTE · 亚组分析",
        Title = "总生存期（OS）森林图",
        Subtitle = "Overall Survival (months) · PARAMCD = OS · 150 mg BID vs 150 mg QD",
        Metrics =
        [
            new ChartExportMetric("受试者数", "8", "例", "试验组 5 例 · 参照组 3 例"),
            new ChartExportMetric("事件数", "4", "例", "试验组 2 例 · 参照组 2 例"),
            new ChartExportMetric("风险比 (HR)", "0.44", null, "95% CI 0.05–3.66"),
            new ChartExportMetric("Log-rank P", "0.444", null, "Peto 单步法"),
        ],
        GroupNotes =
        [
            new ChartExportGroupNote("试验组 150 mg BID", "5 例 · 2 事件", "#DB2777"),
            new ChartExportGroupNote("参照组 150 mg QD", "3 例 · 2 事件", "#64748B"),
        ],
        Footer = "悬停任一行查看事件数、风险比与交互作用检验明细；虚线为 HR = 1。",
        Source = "数据源 ADTTE（亚组变量来自 ADSL）· 按 TRTP 分组 · 8 例受试者",
        GeneratedAt = new DateTime(2026, 12, 16, 14, 20, 0),
    };

    [Fact]
    public void ForestChart_ExportSvg_RendersHeaderRowsStrataConfidenceIntervalsAndAxis()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new ForestChart { Data = Forest("OS", "150 mg BID", "150 mg QD") });

        var svg = chart.ExportSvg(Info(), 1200d, 360d);

        var doc = XDocument.Parse(svg);
        Assert.Equal("svg", doc.Root!.Name.LocalName);
        Assert.Equal("http://www.w3.org/2000/svg", doc.Root.Name.NamespaceName);
        Assert.Contains(">总生存期（OS）森林图</text>", svg);
        Assert.Contains(">风险比 (HR)</text>", svg);
        Assert.Contains(">0.44</text>", svg);
        Assert.Contains(">亚组</text>", svg);
        Assert.Contains(">试验组</text>", svg);
        Assert.Contains(">参照组</text>", svg);
        Assert.Contains(">事件/例数</text>", svg);
        Assert.Contains(">HR (95% CI)</text>", svg);
        Assert.Contains(">总体</text>", svg);
        Assert.Contains(">年龄</text>", svg);
        Assert.Contains(">&lt;65 岁</text>", svg);
        Assert.Contains(">≥65 岁</text>", svg);
        Assert.Contains(">研究部分</text>", svg);
        Assert.Contains(">Dose Escalation</text>", svg);
        Assert.Contains(">MTD/RP2D Dose Case Expansion</text>", svg);
        Assert.Contains(">0.44 (0.05–3.66)</text>", svg);
        Assert.Contains(">0.45 (0.04–4.60)</text>", svg);
        Assert.Contains(">NE</text>", svg);
        Assert.Contains(">交互作用 P = —</text>", svg);
        Assert.Contains(">风险比（试验组 vs 参照组，对数刻度）</text>", svg);
        Assert.Contains(">0.05</text>", svg);
        Assert.Contains(">0.1</text>", svg);
        Assert.Contains(">0.5</text>", svg);
        Assert.Contains(">2</text>", svg);
        Assert.Contains(">5</text>", svg);
        Assert.Contains("stroke=\"#DB2777\"", svg);
        Assert.Contains("fill=\"#DB2777\"", svg);
        Assert.Contains("stroke-dasharray=\"4 4\"", svg);
        Assert.DoesNotContain("<script", svg);
        Assert.True(svg.Length > 10_000);
    }

    [Fact]
    public void ForestChart_ExportSvg_WithShowInteractionPDisabled_HidesInteractionCaptions()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new ForestChart
        {
            Data = Forest("OS", "150 mg BID", "150 mg QD"),
            ShowInteractionP = false,
        });

        var svg = chart.ExportSvg(Info(), 1200d, 360d);

        XDocument.Parse(svg);
        Assert.DoesNotContain("交互作用 P", svg);
        Assert.Contains(">年龄</text>", svg);
        Assert.Contains(">研究部分</text>", svg);
    }

    [Fact]
    public void ForestChart_ExportSvg_WithoutSubgroups_DrawsOverallRowOnly()
    {
        AvaloniaTestHost.EnsureInitialized();
        var data = ForestBuilder.Build(Adtte(), new ForestRequest("OS")).Data!;
        var chart = WithFont(new ForestChart { Data = data });

        var svg = chart.ExportSvg(Info(), 1200d, 240d);

        XDocument.Parse(svg);
        Assert.Contains(">总体</text>", svg);
        Assert.Contains(">0.93 (0.13–6.88)</text>", svg);
        Assert.Contains(">2/3</text>", svg);
        Assert.DoesNotContain(">年龄</text>", svg);
        Assert.DoesNotContain("交互作用 P", svg);
        Assert.DoesNotContain(">NE</text>", svg);
        Assert.Contains(">0.1</text>", svg);
        Assert.Contains(">0.2</text>", svg);
        Assert.Contains(">5</text>", svg);
    }

    [Fact]
    public void ForestChart_ExportHtml_EmbedsGroupNotesAndChartOnlySvg()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new ForestChart { Data = Forest("OS", "150 mg BID", "150 mg QD") });

        var html = chart.ExportHtml(Info(), 1200d, 360d);

        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("<h1>总生存期（OS）森林图</h1>", html);
        Assert.Contains("<div class=\"metric-value\">0.44</div>", html);
        Assert.Contains("<div class=\"group-name\">试验组 150 mg BID</div>", html);
        Assert.Contains("<span class=\"group-dot\" style=\"background:#DB2777\"></span>", html);
        Assert.Contains("5 例 &#183; 2 事件", html);
        Assert.Contains("临床统计图表工作台 · 导出于 2026-12-16 14:20", html);

        var svgStart = html.IndexOf("<svg", StringComparison.Ordinal);
        var svgEnd = html.IndexOf("</svg>", svgStart, StringComparison.Ordinal);
        var chartSvg = html[svgStart..(svgEnd + "</svg>".Length)];
        Assert.Contains("总体", chartSvg);
        Assert.Contains("0.44 (0.05–3.66)", chartSvg);
        Assert.Contains("亚组", chartSvg);
        Assert.DoesNotContain("总生存期（OS）森林图", chartSvg);
        Assert.DoesNotContain("class=\"metrics\"", chartSvg);
        Assert.DoesNotContain("<script", chartSvg);
        XDocument.Parse(chartSvg);
    }

    [Fact]
    public void ForestChart_Export_WithoutDataFallsBackToEmptyState()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new ForestChart());
        var info = new ChartExportInfo { Title = "空状态", GeneratedAt = new DateTime(2026, 12, 16, 14, 20, 0) };

        var svg = chart.ExportSvg(info, 800d, 300d);
        var html = chart.ExportHtml(info, 800d, 300d);

        Assert.Contains("暂无可展示的数据", svg);
        Assert.Contains("暂无可展示的数据", html);
        Assert.DoesNotContain("<script", svg);
        Assert.DoesNotContain("<script", html);
        XDocument.Parse(svg);
    }

    [Fact]
    public void ForestChart_Export_IsDeterministicAndKeepsData()
    {
        AvaloniaTestHost.EnsureInitialized();
        var data = Forest("OS", "150 mg BID", "150 mg QD");
        var chart = WithFont(new ForestChart { Data = data });

        var first = chart.ExportSvg(Info(), 1200d, 360d);
        var second = chart.ExportSvg(Info(), 1200d, 360d);

        Assert.Same(data, chart.Data);
        Assert.Equal(first, second);
        Assert.Contains(">NE</text>", first);
    }
}
