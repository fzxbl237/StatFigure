using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using StatFigure.Charts.Rendering;
using Xunit;

namespace StatFigure.Charts.Tests;

public sealed class SvgChartSurfaceTests
{
    [Fact]
    public void Build_WrapsElementsInStandaloneSvgDocument()
    {
        var surface = new SvgChartSurface(320d, 180d);
        surface.DrawRectangle(
            new ImmutableSolidColorBrush(Color.Parse("#112233")),
            null,
            new RoundedRect(new Rect(10d, 12d, 80d, 24d), 6d));

        var svg = surface.Build();

        Assert.StartsWith("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"320\" height=\"180\" viewBox=\"0 0 320 180\" role=\"img\">", svg);
        Assert.EndsWith("</svg>", svg);
        Assert.Contains("<rect x=\"10\" y=\"12\" width=\"80\" height=\"24\" rx=\"6\" ry=\"6\" fill=\"#112233\" stroke=\"none\"/>", svg);
    }

    [Fact]
    public void Build_SkipsDegenerateShapes()
    {
        var surface = new SvgChartSurface(100d, 100d);
        surface.DrawRectangle(Brushes.Red, null, new RoundedRect(new Rect(0d, 0d, 0d, 10d)));
        surface.DrawEllipse(Brushes.Red, null, new Point(5d, 5d), 0d, 4d);
        surface.DrawLine(new ImmutablePen(Brushes.Black, 0d), new Point(0d, 0d), new Point(10d, 10d));
        surface.DrawPath(new ChartPath(), Brushes.Black, null);

        var svg = surface.Build();

        Assert.DoesNotContain("<rect", svg);
        Assert.DoesNotContain("<ellipse", svg);
        Assert.DoesNotContain("<line", svg);
        Assert.DoesNotContain("<path", svg);
    }

    [Fact]
    public void DrawLine_SerialisesStrokeAttributes()
    {
        var surface = new SvgChartSurface(200d, 100d);
        var pen = new Pen(
            new ImmutableSolidColorBrush(Colors.Red),
            2d,
            dashStyle: new DashStyle([4d, 2d], 1d),
            lineCap: PenLineCap.Round,
            lineJoin: PenLineJoin.Round);

        surface.DrawLine(pen, new Point(1d, 2d), new Point(30.5d, 40d));
        surface.DrawLine(new ImmutablePen(Brushes.Black, 1d), new Point(0d, 0d), new Point(5d, 5d));

        var svg = surface.Build();

        Assert.Contains(
            "<line x1=\"1\" y1=\"2\" x2=\"30.5\" y2=\"40\" stroke=\"#FF0000\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\" stroke-dasharray=\"4 2\" stroke-dashoffset=\"1\"/>",
            svg);
        Assert.Contains("<line x1=\"0\" y1=\"0\" x2=\"5\" y2=\"5\" stroke=\"#000000\" stroke-width=\"1\"/>", svg);
    }

    [Fact]
    public void DrawShapes_UsesSemiTransparentColours()
    {
        var surface = new SvgChartSurface(200d, 100d);
        var translucent = new ImmutableSolidColorBrush(Color.Parse("#3366CC"), 0.5d);

        surface.DrawEllipse(translucent, null, new Point(20d, 30d), 4d, 5d);
        surface.DrawRectangle(null, new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(128, 0, 128, 0)), 1.5d), new RoundedRect(new Rect(0d, 0d, 10d, 10d)));

        var svg = surface.Build();

        Assert.Contains("<ellipse cx=\"20\" cy=\"30\" rx=\"4\" ry=\"5\" fill=\"#3366CC\" fill-opacity=\"0.5\" stroke=\"none\"/>", svg);
        Assert.Contains("fill=\"none\" stroke=\"#008000\" stroke-opacity=\"0.5\" stroke-width=\"1.5\"", svg);
    }

    [Fact]
    public void DrawPath_SerialisesMoveLineCloseCommands()
    {
        var surface = new SvgChartSurface(100d, 100d);
        var path = new ChartPath()
            .MoveTo(new Point(0d, 0d))
            .LineTo(new Point(10d, 0d))
            .LineTo(new Point(5d, 8d))
            .Close();

        surface.DrawPath(path, Brushes.Orange, new ImmutablePen(Brushes.Black, 1d));

        var svg = surface.Build();

        Assert.Contains("<path d=\"M0 0 L10 0 L5 8 Z\" fill=\"#FFA500\" stroke=\"#000000\" stroke-width=\"1\"/>", svg);
    }

    [Fact]
    public void PushScopes_RecordOpacityClipAndTransformAndCloseGroups()
    {
        var surface = new SvgChartSurface(200d, 100d);

        using (surface.PushOpacity(0.25d))
        {
            using (surface.PushClip(new Rect(1d, 2d, 30d, 40d)))
            {
                using (surface.PushTransform(Matrix.CreateTranslation(5d, 7d)))
                {
                    surface.DrawLine(new ImmutablePen(Brushes.Black, 1d), new Point(0d, 0d), new Point(1d, 1d));
                }
            }

            using (surface.PushClip(new Rect(0d, 0d, 10d, 10d)))
            {
            }
        }

        var svg = surface.Build();

        Assert.Contains("<defs><clipPath id=\"clip1\"><rect x=\"1\" y=\"2\" width=\"30\" height=\"40\"/></clipPath><clipPath id=\"clip2\"><rect x=\"0\" y=\"0\" width=\"10\" height=\"10\"/></clipPath></defs>", svg);
        Assert.Contains("<g opacity=\"0.25\"><g clip-path=\"url(#clip1)\"><g transform=\"matrix(1 0 0 1 5 7)\"><line", svg);
        Assert.Contains("</g></g><g clip-path=\"url(#clip2)\"></g></g>", svg);
    }

    [Fact]
    public void DrawText_UsesBaselineMetricsWeightAndFallbackFontStack()
    {
        AvaloniaTestHost.EnsureInitialized();
        var surface = new SvgChartSurface(200d, 100d);
        var text = ChartTextFactory.Create(new FontFamily("Inter"), "A < B & C", 12d, Color.Parse("#0F172A"), FontWeight.SemiBold);

        surface.DrawText(text, new Point(8d, 20d));

        var svg = surface.Build();

        Assert.Contains("x=\"8\" y=\"", svg);
        Assert.Contains("font-size=\"12\" font-weight=\"600\" fill=\"#0F172A\" xml:space=\"preserve\">A &lt; B &amp; C</text>", svg);
        Assert.Contains("font-family=\"&apos;Inter&apos;, &apos;Microsoft YaHei UI&apos;, &apos;PingFang SC&apos;, &apos;Noto Sans CJK SC&apos;, &apos;Segoe UI&apos;, sans-serif\"", svg);
        Assert.True(text.Baseline > 0d);
        Assert.True(text.Width > 0d);
    }

    [Fact]
    public void DrawText_EmptyTextIsSkipped()
    {
        AvaloniaTestHost.EnsureInitialized();
        var surface = new SvgChartSurface(100d, 100d);
        var text = ChartTextFactory.Create(new FontFamily("Inter"), string.Empty, 12d, Colors.Black);

        surface.DrawText(text, new Point(0d, 0d));

        Assert.DoesNotContain("<text", surface.Build());
    }

    [Theory]
    [InlineData(FontWeight.Normal, 400)]
    [InlineData(FontWeight.Medium, 500)]
    [InlineData(FontWeight.SemiBold, 600)]
    [InlineData(FontWeight.Bold, 700)]
    [InlineData(FontWeight.Light, 300)]
    public void ChartText_MapsWeightToNumericCssWeight(FontWeight weight, int expected)
    {
        AvaloniaTestHost.EnsureInitialized();
        var text = ChartTextFactory.Create(new FontFamily("Inter"), "x", 12d, Colors.Black, weight);

        Assert.Equal(expected, text.WeightNumber);
    }

    [Fact]
    public void InteractiveSurface_PushesAttributeGroupsAndAppendsDefinitionsAndMarkup()
    {
        AvaloniaTestHost.EnsureInitialized();
        var surface = new SvgChartSurface(120d, 80d);
        surface.AddDefinition("<filter id=\"f\"/>");
        using (surface.PushAttributeGroup("class=\"grp\" data-sf-row=\"0\""))
        {
            var text = ChartTextFactory.Create(new FontFamily("Inter"), "A", 12d, Colors.Black);
            surface.DrawText(text, new Point(4d, 16d), "class=\"lbl\" data-sf-row=\"0\"");
        }

        surface.AppendMarkup("<script type=\"text/javascript\">//<![CDATA[var ok=1<2;]]></script>");
        var svg = surface.Build();

        Assert.Contains("<defs><filter id=\"f\"/></defs>", svg);
        Assert.Contains("<g class=\"grp\" data-sf-row=\"0\"><text x=\"4\" y=\"", svg);
        Assert.Contains(" class=\"lbl\" data-sf-row=\"0\" xml:space=\"preserve\">A</text></g>", svg);
        Assert.Contains("</g><script type=\"text/javascript\">//<![CDATA[var ok=1<2;]]></script></svg>", svg);
    }

    [Fact]
    public void DrawWrappedText_EmitsOneTextElementPerLaidOutLine()
    {
        AvaloniaTestHost.EnsureInitialized();
        var surface = new SvgChartSurface(200d, 100d);
        var block = ChartTextFactory.CreateBlock(
            new FontFamily("Inter"),
            "No Event of Interest Occurred during this long follow-up description",
            12d,
            Brushes.Black,
            80d,
            2,
            TextTrimming.CharacterEllipsis);

        Assert.NotNull(block.Lines);
        Assert.Equal(2, block.Lines!.Count);
        surface.DrawText(block, new Point(10d, 20d));
        var svg = surface.Build();

        Assert.Equal(2, svg.Split("<text ", StringSplitOptions.None).Length - 1);
        Assert.Contains("…", svg);
    }
}
