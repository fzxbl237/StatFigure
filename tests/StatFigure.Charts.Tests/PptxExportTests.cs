using System.IO.Compression;
using System.Xml.Linq;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Box;
using StatFigure.Core.Charts.Forest;
using StatFigure.Core.Charts.Km;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Spider;
using StatFigure.Core.Charts.Waterfall;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Charts.Tests;

public sealed class PptxExportTests
{
    private static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static XptTable Adtte() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtte.xpt"));

    private static XptTable Adrs() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adrs.xpt"));

    private static XptTable Adtr() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtr.xpt"));

    private static XptTable Adsl() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adsl.xpt"));

    private static PoolPlotData PoolOs() => PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("OS"), Adrs()).Data!;

    private static KmPlotData KmOs() => KmBuilder.Build(Adtte(), new KmRequest("OS")).Data!;

    private static T WithFont<T>(T chart)
        where T : Avalonia.Controls.Control
    {
        chart.SetValue(TextElement.FontFamilyProperty, new FontFamily("Microsoft YaHei UI"));
        return chart;
    }

    private static ChartExportInfo Info(string title) => new()
    {
        Eyebrow = "ADTTE · 时间至事件分析",
        Title = title,
        Subtitle = "Overall Survival (months) · PARAMCD = OS · 按 TRTP 分组",
        Metrics =
        [
            new ChartExportMetric("受试者数", "11", "例", "当前参数下的全部受试者"),
            new ChartExportMetric("事件数", "6", "例", "发生终点事件（CNSR = 0）"),
            new ChartExportMetric("删失数", "5", "例", "删失（CNSR = 1）"),
            new ChartExportMetric("中位持续时间", "20.07", "个月", "范围 1.91 – 37.03 个月"),
        ],
        GroupNotes =
        [
            new ChartExportGroupNote("150 mg QD", "n=3 · 事件 3 · 删失 0 · 中位生存期 11.37 个月", "#2563EB"),
            new ChartExportGroupNote("150 mg BID", "n=5 · 事件 2 · 删失 3 · 中位生存期 31.47 个月", "#0D9488"),
            new ChartExportGroupNote("200 mg BID", "n=3 · 事件 1 · 删失 2 · 中位生存期 22.24 个月", "#F59E0B"),
        ],
        Footer = "悬停条形查看受试者详情，悬停标记查看单次缓解评估。",
        Source = "数据源 ADTTE · 按 TRTP 分组 · 11 例受试者",
        GeneratedAt = new DateTime(2026, 12, 16, 13, 12, 0),
    };

    private static byte[] Dump(string name, byte[] bytes)
    {
        var dir = Environment.GetEnvironmentVariable("STATFIGURE_PPTX_OUT");
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name), bytes);
        }

        return bytes;
    }

    private static (ZipArchive Zip, XDocument Slide, XDocument Presentation) Open(byte[] bytes)
    {
        var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var slideStream = zip.GetEntry("ppt/slides/slide1.xml")!.Open();
        using var presentationStream = zip.GetEntry("ppt/presentation.xml")!.Open();
        return (zip, XDocument.Load(slideStream), XDocument.Load(presentationStream));
    }

    private static void AssertValidPackage(ZipArchive zip, XDocument slide, double width, double height)
    {
        foreach (var required in new[]
        {
            "[Content_Types].xml", "_rels/.rels", "docProps/core.xml", "docProps/app.xml",
            "ppt/presentation.xml", "ppt/_rels/presentation.xml.rels", "ppt/presProps.xml", "ppt/viewProps.xml",
            "ppt/tableStyles.xml", "ppt/theme/theme1.xml", "ppt/slideMasters/slideMaster1.xml",
            "ppt/slideLayouts/slideLayout1.xml", "ppt/slides/slide1.xml", "ppt/slides/_rels/slide1.xml.rels",
        })
        {
            Assert.NotNull(zip.GetEntry(required));
        }

        var spTree = slide.Root!.Element(P + "cSld")!.Element(P + "spTree")!;
        var ids = spTree.Descendants(P + "cNvPr").Select(e => (int)e.Attribute("id")!).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(ids, id => Assert.True(id >= 1));
        Assert.DoesNotContain(1, ids.Skip(1));

        var idSet = ids.ToHashSet();
        foreach (var target in slide.Descendants(P + "spTgt"))
        {
            Assert.Contains((int)target.Attribute("spid")!, idSet);
        }

        foreach (var build in slide.Descendants(P + "bldP"))
        {
            Assert.Contains((int)build.Attribute("spid")!, idSet);
        }

        foreach (var timing in slide.Descendants(P + "cTn").Where(e => e.Attribute("id") is not null))
        {
            Assert.True(int.TryParse((string?)timing.Attribute("id"), out _));
        }

        var sldSz = XDocument.Load(zip.GetEntry("ppt/presentation.xml")!.Open()).Root!.Element(P + "sldSz")!;
        Assert.Equal((long)Math.Round(width * 9525d), (long)sldSz.Attribute("cx")!);
        // Slide height covers the header, chart body and footer, so it is taller than the chart body alone.
        Assert.True((long)sldSz.Attribute("cy")! > (long)Math.Round(height * 9525d));

        var allText = string.Join("\n", slide.Descendants(A + "t").Select(t => t.Value));
        Assert.NotEmpty(allText);
    }

    [Fact]
    public void PoolChart_ExportPptx_BuildsNativeShapesAndTriggerAnimations()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new PoolChart { Data = PoolOs() });

        var bytes = Dump("pool_os.pptx", chart.ExportPptx(Info("总体生存期（OS）泳池图"), 1200d, 620d));
        var (zip, slide, _) = Open(bytes);
        using (zip)
        {
            AssertValidPackage(zip, slide, 1200d, 620d);

            var spTree = slide.Root!.Element(P + "cSld")!.Element(P + "spTree")!;

            // 11 row bar groups + 11 subject detail cards, 11 click hotspots and 11 highlight bands.
            Assert.Equal(22, spTree.Elements(P + "grpSp").Count());
            var names = spTree.Descendants(P + "cNvPr").Select(e => (string)e.Attribute("name")!).ToList();
            Assert.Equal(11, names.Count(n => n.EndsWith(" · 悬停高亮", StringComparison.Ordinal)));
            Assert.Equal(11, names.Count(n => n.EndsWith(" · 条形", StringComparison.Ordinal)));
            Assert.Equal(11, names.Count(n => n.EndsWith(" · 明细卡片", StringComparison.Ordinal)));
            Assert.Equal(11, names.Count(n => n.StartsWith("点击热区 · ", StringComparison.Ordinal)));
            Assert.DoesNotContain(names, n => n.Contains("sf-", StringComparison.Ordinal));

            // Hotspots are transparent (1%) rectangles covering each row band and sit above the chart shapes.
            var topLevel = spTree.Elements().Where(e => e.Name is var n && (n == P + "sp" || n == P + "grpSp")).ToList();
            var hotspotShapes = topLevel
                .Where(e => e.Name == P + "sp" && ((string?)e.Element(P + "nvSpPr")?.Element(P + "cNvPr")?.Attribute("name"))?.StartsWith("点击热区 · ", StringComparison.Ordinal) == true)
                .ToList();
            Assert.Equal(11, hotspotShapes.Count);
            Assert.All(hotspotShapes, shape =>
            {
                var alpha = shape.Descendants(A + "alpha").Single();
                Assert.Equal("1000", (string?)alpha.Attribute("val"));
            });

            // Hotspots come before the cards so an open card receives the click that dismisses it.
            var firstHotspot = topLevel.FindIndex(e => e.Name == P + "sp" && ((string?)e.Element(P + "nvSpPr")?.Element(P + "cNvPr")?.Attribute("name"))?.StartsWith("点击热区 · ", StringComparison.Ordinal) == true);
            var lastCard = topLevel.FindLastIndex(e => e.Name == P + "grpSp" && ((string?)e.Element(P + "nvGrpSpPr")?.Element(P + "cNvPr")?.Attribute("name"))?.EndsWith(" · 明细卡片", StringComparison.Ordinal) == true);
            Assert.True(firstHotspot > 0 && lastCard > firstHotspot);

            // Title and metric text are real text boxes.
            var text = string.Join("\n", slide.Descendants(A + "t").Select(t => t.Value));
            Assert.Contains("总体生存期（OS）泳池图", text);
            Assert.Contains("受试者数", text);
            Assert.Contains("数据源 ADTTE", text);

            // Timing: one main entrance sequence plus one interactive sequence per hotspot and per card.
            var timing = slide.Root!.Element(P + "timing");
            Assert.NotNull(timing);
            var sequences = timing!.Descendants(P + "seq").ToList();
            var mainSeq = Assert.Single(sequences, s => (string?)s.Element(P + "cTn")?.Attribute("nodeType") == "mainSeq");
            Assert.Contains(mainSeq.Descendants(P + "cTn"), c => (string?)c.Attribute("nodeType") == "afterEffect");
            Assert.Equal(11, mainSeq.Descendants(P + "animEffect").Count(e => (string?)e.Attribute("filter") == "wipe(right)"));
            Assert.Equal(22, mainSeq.Descendants(P + "animEffect").Count(e => (string?)e.Attribute("filter") == "fade"));

            var interactive = sequences.Where(s => (string?)s.Element(P + "cTn")?.Attribute("nodeType") == "interactiveSeq").ToList();
            Assert.Equal(22, interactive.Count);
            var idToName = spTree.Descendants(P + "cNvPr").ToDictionary(e => (int)e.Attribute("id")!, e => (string)e.Attribute("name")!);
            foreach (var seq in interactive)
            {
                var trigger = seq.Element(P + "cTn")!.Element(P + "stCondLst")!.Descendants(P + "spTgt").Single();
                var triggerName = idToName[(int)trigger.Attribute("spid")!];
                Assert.True(
                    triggerName.StartsWith("点击热区 · ", StringComparison.Ordinal) || triggerName.EndsWith(" · 明细卡片", StringComparison.Ordinal),
                    $"Unexpected trigger shape: {triggerName}");
                Assert.Equal("onClick", (string?)seq.Element(P + "cTn")!.Element(P + "stCondLst")!.Element(P + "cond")!.Attribute("evt"));

                // Every effect in a click step is either the clickEffect or a withEffect of the same click.
                var nodeTypes = seq.Descendants(P + "cTn").Select(c => (string?)c.Attribute("nodeType")).Where(t => t is "clickEffect" or "withEffect").ToList();
                Assert.NotEmpty(nodeTypes);
                Assert.Equal("clickEffect", nodeTypes[0]);
                Assert.Equal(1, nodeTypes.Count(t => t == "clickEffect"));
            }

            // Activating a row dims the other ten rows to 42% and restores the active one to 100%.
            var rowSequences = interactive.Where(s =>
            {
                var spid = (int)s.Element(P + "cTn")!.Element(P + "stCondLst")!.Descendants(P + "spTgt").Single().Attribute("spid")!;
                return idToName[spid].StartsWith("点击热区 · ", StringComparison.Ordinal);
            }).ToList();
            Assert.Equal(11, rowSequences.Count);
            Assert.All(rowSequences, seq =>
            {
                var opacitySets = seq.Descendants(P + "set")
                    .Where(set => set.Descendants(P + "attrName").Any(a => a.Value == "style.opacity"))
                    .Select(set => (string?)set.Element(P + "to")?.Element(P + "strVal")?.Attribute("val"))
                    .ToList();
                Assert.Equal(10, opacitySets.Count(v => v == "0.42"));
                Assert.Equal(1, opacitySets.Count(v => v == "1"));
                Assert.Contains(seq.Descendants(P + "set"), set => (string?)set.Element(P + "to")?.Element(P + "strVal")?.Attribute("val") == "hidden");
                Assert.Contains(seq.Descendants(P + "set"), set => (string?)set.Element(P + "to")?.Element(P + "strVal")?.Attribute("val") == "visible");
            });

            // Hover-only layers (11 bands, 11 cards, 11 hover labels and 11 hover values) are parked below the slide
            // so the slide canvas stays clean in edit view and in the idle slideshow state.
            var slideHeight = (double)(long)XDocument.Load(zip.GetEntry("ppt/presentation.xml")!.Open()).Root!.Element(P + "sldSz")!.Attribute("cy")! / 9525d;
            var parkedShapes = spTree.Elements(P + "sp")
                .Where(sp => (long)sp.Element(P + "spPr")!.Element(A + "xfrm")!.Element(A + "off")!.Attribute("y")! / 9525d >= slideHeight)
                .ToList();
            var parkedGroups = spTree.Elements(P + "grpSp")
                .Where(g => (long)g.Element(P + "grpSpPr")!.Element(A + "xfrm")!.Element(A + "off")!.Attribute("y")! / 9525d >= slideHeight)
                .ToList();
            Assert.Equal(11, parkedGroups.Count);
            Assert.Equal(33, parkedShapes.Count);
            Assert.All(parkedGroups, g =>
            {
                var xfrm = g.Element(P + "grpSpPr")!.Element(A + "xfrm")!;
                var x = (long)xfrm.Element(A + "off")!.Attribute("x")! / 9525d;
                var w = (long)xfrm.Element(A + "ext")!.Attribute("cx")! / 9525d;
                var h = (long)xfrm.Element(A + "ext")!.Attribute("cy")! / 9525d;
                Assert.InRange(x, 7d, 1200d - w - 7d);
                Assert.True(w > 100d && h > 60d);
            });

            // Every parked layer gets exactly one vertical motion path that slides it back up into place.
            var expectedFraction = (-(slideHeight + 140d) / slideHeight).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            var expectedPath = "M 0 0 L 0 " + expectedFraction;
            var motions = timing.Descendants(P + "animMotion").ToList();
            Assert.Equal(44, motions.Count);
            Assert.All(motions, motion =>
            {
                Assert.Equal("layout", (string?)motion.Attribute("origin"));
                Assert.Equal("relative", (string?)motion.Attribute("pathEditMode"));
                Assert.Equal(expectedPath, (string?)motion.Attribute("path"));
            });
            var parkedIds = parkedShapes.Select(sp => (int)sp.Element(P + "nvSpPr")!.Element(P + "cNvPr")!.Attribute("id")!)
                .Concat(parkedGroups.Select(g => (int)g.Element(P + "nvGrpSpPr")!.Element(P + "cNvPr")!.Attribute("id")!))
                .ToHashSet();
            var motionTargets = motions.Select(m => (int)m.Descendants(P + "spTgt").Single().Attribute("spid")!).ToList();
            Assert.Equal(parkedIds.OrderBy(id => id), motionTargets.OrderBy(id => id));

            // Shape exit effects stay in build group 0 (group 1 broke band fade-outs in PowerPoint).
            Assert.DoesNotContain(timing.Descendants(P + "cTn"), c => (string?)c.Attribute("grpId") == "1");
            Assert.DoesNotContain(timing.Descendants(P + "bldP"), b => (string?)b.Attribute("grpId") == "1");
        }
    }

    [Fact]
    public void KmChart_ExportPptx_IsStaticNativeShapesWithoutTiming()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new KmChart { Data = KmOs() });

        var bytes = Dump("km_os.pptx", chart.ExportPptx(Info("总体生存期（OS）Kaplan-Meier 曲线"), 1200d, 620d));
        var (zip, slide, _) = Open(bytes);
        using (zip)
        {
            AssertValidPackage(zip, slide, 1200d, 620d);
            Assert.Null(slide.Root!.Element(P + "timing"));

            var spTree = slide.Root!.Element(P + "cSld")!.Element(P + "spTree")!;
            Assert.Empty(spTree.Elements(P + "grpSp"));
            Assert.True(spTree.Elements(P + "sp").Count() > 40);

            // Custom geometry carries the step curves and confidence bands; text carries the labels.
            Assert.NotEmpty(spTree.Descendants(A + "custGeom"));
            var text = string.Join("\n", slide.Descendants(A + "t").Select(t => t.Value));
            Assert.Contains("总体生存期（OS）Kaplan-Meier 曲线", text);
            Assert.Contains("中位持续时间", text);
            Assert.Contains("150 mg BID", text);
        }
    }

    [Fact]
    public void PoolChart_ExportPptx_EmptyData_ProducesStaticSlideWithoutTiming()
    {
        AvaloniaTestHost.EnsureInitialized();
        var chart = WithFont(new PoolChart());

        var bytes = chart.ExportPptx(Info("空数据"), 1200d, 620d);
        var (zip, slide, _) = Open(bytes);
        using (zip)
        {
            AssertValidPackage(zip, slide, 1200d, 620d);
            Assert.Null(slide.Root!.Element(P + "timing"));
            var text = string.Join("\n", slide.Descendants(A + "t").Select(t => t.Value));
            Assert.Contains("空数据", text);
        }
    }

    [Fact]
    public void AllCharts_ExportPptx_ProduceWellFormedPackages()
    {
        AvaloniaTestHost.EnsureInitialized();
        var info = Info("测试图表");
        var charts = new (string Name, Func<byte[]> Build, bool Interactive)[]
        {
            ("pool", () => WithFont(new PoolChart { Data = PoolOs() }).ExportPptx(info, 1200d, 620d), true),
            ("km", () => WithFont(new KmChart { Data = KmOs() }).ExportPptx(info, 1200d, 620d), false),
            ("waterfall", () => WithFont(new WaterfallChart { Data = WaterfallBuilder.Build(Adtr(), new WaterfallRequest("SUMDIAM"), Adrs()).Data! }).ExportPptx(info, 1200d, 620d), false),
            ("spider", () => WithFont(new SpiderChart { Data = SpiderBuilder.Build(Adtr(), new SpiderRequest("SUMDIAM"), Adrs()).Data! }).ExportPptx(info, 1200d, 620d), false),
            ("forest", () => WithFont(new ForestChart { Data = ForestBuilder.Build(Adtte(), new ForestRequest("OS"), Adsl()).Data! }).ExportPptx(info, 1200d, 620d), false),
            ("box", () => WithFont(new BoxChart { Data = BoxBuilder.Build(Adtr(), new BoxPlotRequest("SUMDIAM")).Data! }).ExportPptx(info, 1200d, 620d), false),
        };

        foreach (var (name, build, interactive) in charts)
        {
            var bytes = Dump($"{name}.pptx", build());
            var (zip, slide, _) = Open(bytes);
            using (zip)
            {
                AssertValidPackage(zip, slide, 1200d, 620d);
                Assert.Equal(interactive, slide.Root!.Element(P + "timing") is not null);
                var shapes = slide.Descendants(P + "sp").Count();
                Assert.True(shapes > 20, $"{name} produced only {shapes} shapes");
            }
        }
    }
}
