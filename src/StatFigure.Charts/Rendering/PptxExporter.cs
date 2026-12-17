using System.Globalization;
using System.IO.Compression;
using System.Text;
using Avalonia;
using Avalonia.Media;

namespace StatFigure.Charts.Rendering;

/// <summary>
/// Serialises a <see cref="PptxChartSurface"/> scene into a single-slide PowerPoint presentation (.pptx) built from
/// native, editable shapes. Charts that recorded interactive <c>sf-*</c> hooks (the pool plot) additionally get
/// PowerPoint timing XML: a staggered entrance reveal plus click-triggered hover states (highlight band, detail card,
/// dimmed rows and label swaps) that reproduce the on-screen hover interaction.
/// </summary>
public static class PptxExporter
{
    private const double EmuPerPixel = 9525d;
    private const double DimOpacity = 0.42d;
    private const int ClickStepsPerTrigger = 1;

    /// <summary>Distance below the slide bottom where hover-only layers are parked while idle.</summary>
    private const double ParkGap = 140d;

    private const string NsA = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string NsP = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string NsR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Builds the complete .pptx package for the recorded scene.</summary>
    public static byte[] Build(PptxChartSurface surface, ChartExportInfo info, double chartWidth, double chartTop, double chartHeight)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(info);

        var interactive = surface.Nodes.Any(n => n.Class == "sf-band" && n.Row is not null);
        var scene = interactive ? BuildInteractiveScene(surface, chartWidth, chartTop, chartHeight) : BuildStaticScene(surface);
        if (scene.Interactive)
        {
            ParkHoverLayers(scene, surface.Height + ParkGap);
        }

        AssignIds(scene.Nodes);
        AssignNames(scene.Nodes, scene.Rows);

        var slideXml = BuildSlideXml(scene, surface.Width, surface.Height);
        return Pack(surface.Width, surface.Height, slideXml, info);
    }

    // ------------------------------------------------------------------ scene construction

    private sealed class RowState
    {
        public int Row;
        public string SubjectId = string.Empty;
        public PptxGroupNode? Body;
        public PptxShapeNode? Band;
        public PptxNode? IdleLabel;
        public PptxNode? HoverLabel;
        public PptxNode? IdleValue;
        public PptxNode? HoverValue;
        public PptxGroupNode? Card;
        public PptxShapeNode? Hotspot;
    }

    private sealed class Scene
    {
        public bool Interactive;
        public List<PptxNode> Nodes = [];
        public List<RowState> Rows = [];
    }

    private static Scene BuildStaticScene(PptxChartSurface surface)
    {
        var scene = new Scene { Interactive = false };
        foreach (var node in surface.Nodes)
        {
            if (node.Reference || node.Hidden)
            {
                continue;
            }

            scene.Nodes.Add(node);
        }

        return scene;
    }

    private static Scene BuildInteractiveScene(PptxChartSurface surface, double chartWidth, double chartTop, double chartHeight)
    {
        var scene = new Scene { Interactive = true };
        var rows = new SortedDictionary<int, RowState>();
        var cards = new List<(RowState Row, PptxGroupNode Card)>();

        RowState GetRow(int index)
        {
            if (!rows.TryGetValue(index, out var state))
            {
                state = new RowState { Row = index };
                rows[index] = state;
            }

            return state;
        }

        foreach (var node in surface.Nodes)
        {
            if (node.Reference)
            {
                continue;
            }

            var cls = node.Class ?? string.Empty;
            if (cls is "sf-ref" or "sf-marker" or "sf-m-hov" or "sf-tip-marker")
            {
                continue;
            }

            if (node.Hidden && cls is not ("sf-band" or "sf-lhv" or "sf-vhv" or "sf-tip-subject"))
            {
                continue;
            }

            if (cls == "sf-tip-subject" && node is PptxGroupNode cardNode && node.Row is int cardRow)
            {
                var state = GetRow(cardRow);
                state.Card = cardNode;
                cards.Add((state, cardNode));
                continue;
            }

            if (node.Row is int rowIndex)
            {
                var state = GetRow(rowIndex);
                switch (cls)
                {
                    case "sf-body" when node is PptxGroupNode body:
                        state.Body = body;
                        break;
                    case "sf-band" when node is PptxShapeNode band:
                        state.Band = band;
                        break;
                    case "sf-lid":
                        state.IdleLabel = node;
                        break;
                    case "sf-lhv":
                        state.HoverLabel = node;
                        break;
                    case "sf-vid":
                        state.IdleValue = node;
                        break;
                    case "sf-vhv":
                        state.HoverValue = node;
                        break;
                }
            }

            scene.Nodes.Add(node);
        }

        // Position each detail card next to its bar end (same flipping/clamping rules as the live chart) and read the
        // subject id from the row label so shapes get readable names in PowerPoint's selection pane.
        foreach (var state in rows.Values)
        {
            state.SubjectId = FirstText(state.IdleLabel) ?? FirstText(state.HoverLabel) ?? $"#{state.Row + 1}";
        }

        foreach (var (state, card) in cards)
        {
            var cardWidth = card.TagWidth > 0d ? card.TagWidth : BoundsOf(card).Width;
            var cardHeight = card.TagHeight > 0d ? card.TagHeight : BoundsOf(card).Height;
            var band = state.Band?.Bounds ?? (state.Body is not null ? BoundsOf(state.Body) : new Rect(0d, chartTop, 1d, 1d));
            var body = state.Body is not null ? BoundsOf(state.Body) : band;
            var rowCenterY = band.Y + band.Height / 2d;
            var pointerX = body.X + body.Width;
            var cardX = pointerX + 18d;
            if (cardX + cardWidth > chartWidth - 8d)
            {
                cardX = pointerX - 18d - cardWidth;
            }

            cardX = Math.Clamp(cardX, 8d, Math.Max(8d, chartWidth - cardWidth - 8d));
            var cardY = Math.Clamp(rowCenterY - chartTop - cardHeight / 2d, 8d, Math.Max(8d, chartHeight - cardHeight - 8d)) + chartTop;
            var current = BoundsOf(card);
            Shift(card, cardX - current.X, cardY - current.Y);
        }

        // Transparent click hotspots sit above the chart but below the cards, so clicking a row activates it while
        // clicking an open card dismisses it.
        foreach (var state in rows.Values)
        {
            var band = state.Band?.Bounds ?? (state.Body is not null ? BoundsOf(state.Body) : new Rect(0d, 0d, 1d, 1d));
            var hotspot = new PptxShapeNode
            {
                Kind = PptxShapeKind.Rectangle,
                Bounds = band,
                FillColor = Colors.White,
                FillAlpha = 0.01d,
                Class = "sf-hotspot",
                Row = state.Row,
            };
            state.Hotspot = hotspot;
            scene.Nodes.Add(hotspot);
        }

        foreach (var (_, card) in cards)
        {
            scene.Nodes.Add(card);
        }

        scene.Rows = [.. rows.Values];
        return scene;
    }

    /// <summary>
    /// Moves every hover-only layer (highlight bands, detail cards and the bold hover label/value variants) below the
    /// slide. PowerPoint shows shapes with click-triggered entrance animations in edit view and at the start of a
    /// slideshow, so parking them keeps the slide clean; their activation effects animate them back into place.
    /// </summary>
    private static void ParkHoverLayers(Scene scene, double parkOffset)
    {
        foreach (var row in scene.Rows)
        {
            if (row.Band is { } band)
            {
                Park(band, parkOffset);
            }

            if (row.Card is { } card)
            {
                Park(card, parkOffset);
            }

            if (row.HoverLabel is { } hoverLabel)
            {
                Park(hoverLabel, parkOffset);
            }

            if (row.HoverValue is { } hoverValue)
            {
                Park(hoverValue, parkOffset);
            }
        }
    }

    private static void Park(PptxNode node, double parkOffset)
    {
        node.Parked = true;
        Shift(node, 0d, parkOffset);
    }

    private static string? FirstText(PptxNode? node)
    {
        switch (node)
        {
            case PptxShapeNode { Text: { Length: > 0 } text }:
                return text;
            case PptxGroupNode group:
                foreach (var child in group.Children)
                {
                    if (FirstText(child) is { Length: > 0 } text)
                    {
                        return text;
                    }
                }

                break;
        }

        return null;
    }

    private static Rect BoundsOf(PptxNode node)
    {
        if (node is PptxShapeNode shape)
        {
            return shape.Bounds;
        }

        if (node is PptxGroupNode group)
        {
            var minX = double.MaxValue;
            var minY = double.MaxValue;
            var maxX = double.MinValue;
            var maxY = double.MinValue;
            foreach (var child in group.Children)
            {
                var bounds = BoundsOf(child);
                minX = Math.Min(minX, bounds.X);
                minY = Math.Min(minY, bounds.Y);
                maxX = Math.Max(maxX, bounds.X + bounds.Width);
                maxY = Math.Max(maxY, bounds.Y + bounds.Height);
            }

            if (minX <= maxX && minY <= maxY)
            {
                return new Rect(minX, minY, Math.Max(maxX - minX, 0.01d), Math.Max(maxY - minY, 0.01d));
            }
        }

        return new Rect(0d, 0d, 1d, 1d);
    }

    private static void Shift(PptxNode node, double dx, double dy)
    {
        switch (node)
        {
            case PptxGroupNode group:
                foreach (var child in group.Children)
                {
                    Shift(child, dx, dy);
                }

                break;
            case PptxShapeNode shape:
                shape.Bounds = new Rect(shape.Bounds.X + dx, shape.Bounds.Y + dy, shape.Bounds.Width, shape.Bounds.Height);
                if (shape.Kind == PptxShapeKind.Line)
                {
                    shape.LineStart = new Point(shape.LineStart.X + dx, shape.LineStart.Y + dy);
                    shape.LineEnd = new Point(shape.LineEnd.X + dx, shape.LineEnd.Y + dy);
                }

                if (shape.PathCommands is { } commands)
                {
                    var shifted = new List<ChartPathCommand>(commands.Count);
                    foreach (var command in commands)
                    {
                        shifted.Add(command.Kind == ChartPathCommandKind.Close
                            ? command
                            : new ChartPathCommand(command.Kind, new Point(command.Point.X + dx, command.Point.Y + dy), command.Filled));
                    }

                    shape.PathCommands = shifted;
                }

                break;
        }
    }

    private static void AssignIds(List<PptxNode> nodes)
    {
        var nextId = 2;
        foreach (var node in nodes)
        {
            AssignId(node, ref nextId);
        }
    }

    private static void AssignId(PptxNode node, ref int nextId)
    {
        node.Id = nextId++;
        if (node is PptxGroupNode group)
        {
            foreach (var child in group.Children)
            {
                AssignId(child, ref nextId);
            }
        }
    }

    private static void AssignNames(List<PptxNode> nodes, List<RowState> rows)
    {
        var rowLookup = rows.ToDictionary(r => r.Row);
        foreach (var node in nodes)
        {
            AssignName(node, rowLookup);
        }
    }

    private static void AssignName(PptxNode node, Dictionary<int, RowState> rows, bool isChild = false)
    {
        RowState? state = null;
        if (!isChild && node.Row is int row && rows.TryGetValue(row, out var found))
        {
            state = found;
        }

        var subject = state?.SubjectId ?? $"第 {(node.Row ?? 0) + 1} 行";
        if (isChild)
        {
            node.Name = node switch
            {
                PptxShapeNode { Text: { Length: > 0 } text } => $"文本 · {Truncate(text)}",
                PptxShapeNode { Kind: PptxShapeKind.Ellipse } => "椭圆",
                PptxShapeNode { Kind: PptxShapeKind.Line } => "线条",
                PptxShapeNode { Kind: PptxShapeKind.Path } => "路径",
                PptxShapeNode { CornerRadius: > 0.01d } => "圆角矩形",
                PptxShapeNode => "矩形",
                _ => "组合",
            };
        }
        else
        {
            node.Name = node.Class switch
            {
                "sf-band" => $"{subject} · 悬停高亮",
                "sf-body" => $"{subject} · 条形",
                "sf-tip-subject" => $"{subject} · 明细卡片",
                "sf-hotspot" => $"点击热区 · {subject}",
                "sf-lid" or "sf-lhv" => $"受试者标签 · {subject}",
                "sf-vid" or "sf-vhv" => $"数值标签 · {subject}",
                _ => node is PptxShapeNode { Text: { Length: > 0 } text }
                    ? $"文本 · {Truncate(text)}"
                    : node is PptxGroupNode
                        ? "组合"
                        : "形状",
            };
        }

        if (node is PptxGroupNode group)
        {
            foreach (var child in group.Children)
            {
                if (child.Name.Length == 0)
                {
                    AssignName(child, rows, isChild: true);
                }
            }
        }
    }

    private static string Truncate(string text)
    {
        var single = text.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
        return single.Length <= 18 ? single : single[..17] + "…";
    }

    // ------------------------------------------------------------------ slide XML

    private static string BuildSlideXml(Scene scene, double width, double height)
    {
        var sb = new StringBuilder(1 << 20);
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        sb.Append("<p:sld xmlns:a=\"").Append(NsA).Append("\" xmlns:r=\"").Append(NsR).Append("\" xmlns:p=\"").Append(NsP).Append("\">");
        sb.Append("<p:cSld><p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg><p:spTree>");
        sb.Append("<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>");
        sb.Append("<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>");

        foreach (var node in scene.Nodes)
        {
            WriteNode(sb, node);
        }

        sb.Append("</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>");

        if (scene.Interactive && scene.Rows.Count > 0)
        {
            var slideHeight = Math.Max(height, 1d);
            var timing = new TimingWriter { MotionFraction = -(slideHeight + ParkGap) / slideHeight };
            sb.Append(timing.Build(scene.Rows));
        }

        sb.Append("</p:sld>");
        _ = width;
        return sb.ToString();
    }

    private static void WriteNode(StringBuilder sb, PptxNode node)
    {
        if (node is PptxGroupNode group)
        {
            WriteGroup(sb, group);
        }
        else if (node is PptxShapeNode shape)
        {
            WriteShape(sb, shape);
        }
    }

    private static void WriteGroup(StringBuilder sb, PptxGroupNode group)
    {
        var bounds = BoundsOf(group);
        var x = Px(bounds.X);
        var y = Px(bounds.Y);
        var cx = Math.Max(1L, Px(bounds.Width));
        var cy = Math.Max(1L, Px(bounds.Height));
        sb.Append("<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"").Append(group.Id).Append("\" name=\"").Append(EscapeAttr(group.Name)).Append("\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>");
        sb.Append("<p:grpSpPr><a:xfrm><a:off x=\"").Append(x).Append("\" y=\"").Append(y).Append("\"/><a:ext cx=\"").Append(cx).Append("\" cy=\"").Append(cy)
            .Append("\"/><a:chOff x=\"").Append(x).Append("\" y=\"").Append(y).Append("\"/><a:chExt cx=\"").Append(cx).Append("\" cy=\"").Append(cy).Append("\"/></a:xfrm></p:grpSpPr>");
        foreach (var child in group.Children)
        {
            WriteNode(sb, child);
        }

        sb.Append("</p:grpSp>");
    }

    private static void WriteShape(StringBuilder sb, PptxShapeNode shape)
    {
        if (shape.Kind == PptxShapeKind.Text)
        {
            WriteTextShape(sb, shape);
            return;
        }

        sb.Append("<p:sp><p:nvSpPr><p:cNvPr id=\"").Append(shape.Id).Append("\" name=\"").Append(EscapeAttr(shape.Name)).Append("\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>");

        var bounds = shape.Bounds;
        var x = Px(bounds.X);
        var y = Px(bounds.Y);
        var cx = Math.Max(1L, Px(bounds.Width));
        var cy = Math.Max(1L, Px(bounds.Height));

        sb.Append("<a:xfrm");
        if (Math.Abs(shape.RotationDegrees) > 0.01d)
        {
            sb.Append(" rot=\"").Append(RoundToInt(shape.RotationDegrees * 60000d)).Append('"');
        }

        if (shape.FlipHorizontal)
        {
            sb.Append(" flipH=\"1\"");
        }

        if (shape.FlipVertical)
        {
            sb.Append(" flipV=\"1\"");
        }

        sb.Append("><a:off x=\"").Append(x).Append("\" y=\"").Append(y).Append("\"/><a:ext cx=\"").Append(cx).Append("\" cy=\"").Append(cy).Append("\"/></a:xfrm>");

        switch (shape.Kind)
        {
            case PptxShapeKind.Rectangle:
                if (shape.CornerRadius > 0.01d)
                {
                    var radius = Math.Min(shape.CornerRadius, Math.Min(bounds.Width, bounds.Height) / 2d);
                    var adj = (int)Math.Round(Math.Clamp(radius / Math.Max(0.001d, Math.Min(bounds.Width, bounds.Height)) * 100000d, 0d, 50000d));
                    sb.Append("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val ").Append(adj).Append("\"/></a:avLst></a:prstGeom>");
                }
                else
                {
                    sb.Append("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>");
                }

                break;
            case PptxShapeKind.Ellipse:
                sb.Append("<a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom>");
                break;
            case PptxShapeKind.Line:
                sb.Append("<a:prstGeom prst=\"line\"><a:avLst/></a:prstGeom>");
                break;
            case PptxShapeKind.Path:
                WriteCustomGeometry(sb, shape);
                break;
        }

        if (shape.Kind == PptxShapeKind.Line)
        {
            sb.Append("<a:noFill/>");
        }
        else
        {
            WriteFill(sb, shape.FillColor, shape.FillAlpha);
        }

        WriteLine(sb, shape);
        WriteShadow(sb, shape);
        sb.Append("</p:spPr>");

        if (shape.Kind != PptxShapeKind.Line)
        {
            sb.Append("<p:txBody><a:bodyPr rtlCol=\"0\" anchor=\"ctr\"/><a:lstStyle/><a:p><a:endParaRPr lang=\"zh-CN\"/></a:p></p:txBody>");
        }

        sb.Append("</p:sp>");
    }

    private static void WriteTextShape(StringBuilder sb, PptxShapeNode shape)
    {
        var rotation = Math.Abs(shape.RotationDegrees) > 0.01d;
        var boxWidth = Math.Max(shape.TextWidth, 1d) + 4d;
        var boxHeight = Math.Max(shape.TextHeight, 1d) + 2d;
        double left;
        double top;
        if (rotation)
        {
            var centerX = shape.Bounds.X + shape.Bounds.Width / 2d;
            var centerY = shape.Bounds.Y + shape.Bounds.Height / 2d;
            left = centerX - boxWidth / 2d;
            top = centerY - boxHeight / 2d;
        }
        else
        {
            left = shape.Bounds.X;
            top = shape.Bounds.Y - 1d;
        }

        sb.Append("<p:sp><p:nvSpPr><p:cNvPr id=\"").Append(shape.Id).Append("\" name=\"").Append(EscapeAttr(shape.Name)).Append("\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr><p:spPr>");
        sb.Append("<a:xfrm");
        if (rotation)
        {
            sb.Append(" rot=\"").Append(RoundToInt(shape.RotationDegrees * 60000d)).Append('"');
        }

        sb.Append("><a:off x=\"").Append(Px(left)).Append("\" y=\"").Append(Px(top)).Append("\"/><a:ext cx=\"").Append(Math.Max(1L, Px(boxWidth))).Append("\" cy=\"").Append(Math.Max(1L, Px(boxHeight))).Append("\"/></a:xfrm>");
        sb.Append("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:noFill/><a:ln><a:noFill/></a:ln></p:spPr>");
        sb.Append("<p:txBody><a:bodyPr wrap=\"none\" lIns=\"0\" tIns=\"0\" rIns=\"0\" bIns=\"0\" anchor=\"ctr\" rtlCol=\"0\"><a:noAutofit/></a:bodyPr><a:lstStyle/><a:p><a:pPr algn=\"l\"/><a:r>");

        var size = Math.Max(100, (int)Math.Round(shape.FontSize * 75d));
        var font = EscapeAttr(shape.FontFamily);
        sb.Append("<a:rPr lang=\"zh-CN\" altLang=\"en-US\" sz=\"").Append(size).Append("\" b=\"").Append(shape.Bold ? "1" : "0").Append("\" dirty=\"0\">");
        sb.Append("<a:solidFill>").Append(SrgbClr(shape.TextColor, shape.TextAlpha)).Append("</a:solidFill>");
        sb.Append("<a:latin typeface=\"").Append(font).Append("\"/><a:ea typeface=\"").Append(font).Append("\"/><a:cs typeface=\"").Append(font).Append("\"/>");
        sb.Append("</a:rPr><a:t>").Append(EscapeText(shape.Text ?? string.Empty)).Append("</a:t></a:r></a:p></p:txBody></p:sp>");
    }

    private static void WriteCustomGeometry(StringBuilder sb, PptxShapeNode shape)
    {
        var bounds = shape.Bounds;
        var w = Math.Max(1L, Px(bounds.Width));
        var h = Math.Max(1L, Px(bounds.Height));
        sb.Append("<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"0\" t=\"0\" r=\"").Append(w).Append("\" b=\"").Append(h).Append("\"/><a:pathLst><a:path w=\"").Append(w).Append("\" h=\"").Append(h).Append('"');
        if (!shape.PathFilled || shape.FillColor is null)
        {
            sb.Append(" fill=\"none\"");
        }

        if (shape.StrokeColor is null)
        {
            sb.Append(" stroke=\"false\"");
        }

        sb.Append('>');
        if (shape.PathCommands is { } commands)
        {
            foreach (var command in commands)
            {
                switch (command.Kind)
                {
                    case ChartPathCommandKind.MoveTo:
                        sb.Append("<a:moveTo><a:pt x=\"").Append(PathX(command.Point.X - bounds.X, w)).Append("\" y=\"").Append(PathY(command.Point.Y - bounds.Y, h)).Append("\"/></a:moveTo>");
                        break;
                    case ChartPathCommandKind.LineTo:
                        sb.Append("<a:lnTo><a:pt x=\"").Append(PathX(command.Point.X - bounds.X, w)).Append("\" y=\"").Append(PathY(command.Point.Y - bounds.Y, h)).Append("\"/></a:lnTo>");
                        break;
                    case ChartPathCommandKind.Close:
                        sb.Append("<a:close/>");
                        break;
                }
            }
        }

        sb.Append("</a:path></a:pathLst></a:custGeom>");
    }

    private static long PathX(double dx, long width) => Math.Clamp((long)Math.Round(dx * EmuPerPixel), 0L, width);

    private static long PathY(double dy, long height) => Math.Clamp((long)Math.Round(dy * EmuPerPixel), 0L, height);

    private static void WriteFill(StringBuilder sb, Color? color, double alpha)
    {
        if (color is { } c)
        {
            sb.Append("<a:solidFill>").Append(SrgbClr(c, alpha)).Append("</a:solidFill>");
        }
        else
        {
            sb.Append("<a:noFill/>");
        }
    }

    private static void WriteLine(StringBuilder sb, PptxShapeNode shape)
    {
        if (shape.StrokeColor is not { } color || shape.StrokeWidth <= 0d)
        {
            sb.Append("<a:ln><a:noFill/></a:ln>");
            return;
        }

        sb.Append("<a:ln w=\"").Append(Math.Max(1L, Px(shape.StrokeWidth))).Append("\" cap=\"").Append(shape.StrokeRoundCap ? "rnd" : "flat").Append("\">");
        sb.Append("<a:solidFill>").Append(SrgbClr(color, shape.StrokeAlpha)).Append("</a:solidFill>");
        if (shape.StrokeDotted)
        {
            sb.Append("<a:prstDash val=\"sysDot\"/>");
        }
        else if (shape.StrokeDashed)
        {
            sb.Append("<a:prstDash val=\"dash\"/>");
        }
        else
        {
            sb.Append("<a:prstDash val=\"solid\"/>");
        }

        sb.Append(shape.StrokeRoundJoin ? "<a:round/>" : "<a:miter lim=\"800000\"/>");
        sb.Append("</a:ln>");
    }

    private static void WriteShadow(StringBuilder sb, PptxShapeNode shape)
    {
        if (shape.Shadow is not { } shadow || shape.ShadowAlpha <= 0.001d)
        {
            return;
        }

        var distance = Math.Sqrt(shadow.OffsetX * shadow.OffsetX + shadow.OffsetY * shadow.OffsetY);
        var degrees = Math.Atan2(shadow.OffsetY, shadow.OffsetX) * 180d / Math.PI;
        if (degrees < 0d)
        {
            degrees += 360d;
        }

        sb.Append("<a:effectLst><a:outerShdw blurRad=\"").Append(Math.Max(0L, Px(shadow.Blur))).Append("\" dist=\"").Append(Px(distance)).Append("\" dir=\"")
            .Append(RoundToInt(degrees * 60000d)).Append("\" algn=\"ctr\" rotWithShape=\"0\">").Append(SrgbClr(shadow.Color, shape.ShadowAlpha)).Append("</a:outerShdw></a:effectLst>");
    }

    private static string SrgbClr(Color color, double alpha)
    {
        var sb = new StringBuilder(64);
        sb.Append("<a:srgbClr val=\"").Append(color.R.ToString("X2", CultureInfo.InvariantCulture)).Append(color.G.ToString("X2", CultureInfo.InvariantCulture)).Append(color.B.ToString("X2", CultureInfo.InvariantCulture)).Append('"');
        if (alpha < 0.999d)
        {
            sb.Append("><a:alpha val=\"").Append(RoundToInt(Math.Clamp(alpha, 0d, 1d) * 100000d)).Append("\"/></a:srgbClr>");
        }
        else
        {
            sb.Append("/>");
        }

        return sb.ToString();
    }

    private static long Px(double pixels) => (long)Math.Round(pixels * EmuPerPixel);

    private static int RoundToInt(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    private static string F(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string EscapeText(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        foreach (var ch in text)
        {
            switch (ch)
            {
                case '&':
                    sb.Append("&amp;");
                    break;
                case '<':
                    sb.Append("&lt;");
                    break;
                case '>':
                    sb.Append("&gt;");
                    break;
                default:
                    if (ch >= 0x20 || ch is '\t' or '\n' or '\r')
                    {
                        sb.Append(ch);
                    }

                    break;
            }
        }

        return sb.ToString();
    }

    private static string EscapeAttr(string text)
        => EscapeText(text).Replace("\"", "&quot;", StringComparison.Ordinal).Replace("'", "&apos;", StringComparison.Ordinal);

    // ------------------------------------------------------------------ timing XML

    private sealed class TimingWriter
    {
        private readonly StringBuilder _sb = new();
        private readonly List<(int Spid, int GrpId)> _builds = [];
        private readonly HashSet<(int Spid, int GrpId)> _buildSet = [];
        private int _nextId = 1;
        private bool _stepFirst;

        /// <summary>Vertical motion path delta (fraction of the slide height) for parked hover layers.</summary>
        public double MotionFraction { get; init; }

        public string Build(IReadOnlyList<RowState> rows)
        {
            _sb.Clear();
            _sb.Append("<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"><p:childTnLst>");
            AppendMainSequence(rows);

            foreach (var row in rows)
            {
                if (row.Hotspot is { } hotspot)
                {
                    AppendInteractiveSequence(hotspot, sb => AppendActivateRow(sb, row, rows));
                }

                if (row.Card is { } card)
                {
                    AppendInteractiveSequence(card, sb => AppendDeactivateAll(sb, rows));
                }
            }

            _sb.Append("</p:childTnLst></p:cTn></p:par></p:tnLst>");
            if (_builds.Count > 0)
            {
                _sb.Append("<p:bldLst>");
                foreach (var (spid, grpId) in _builds)
                {
                    _sb.Append("<p:bldP spid=\"").Append(spid).Append("\" grpId=\"").Append(grpId).Append("\" animBg=\"1\"/>");
                }

                _sb.Append("</p:bldLst>");
            }

            _sb.Append("</p:timing>");
            return _sb.ToString();
        }

        private void AppendMainSequence(IReadOnlyList<RowState> rows)
        {
            var mainId = Next();
            _sb.Append("<p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"").Append(mainId).Append("\" dur=\"indefinite\" nodeType=\"mainSeq\"><p:childTnLst>");
            var groupId = Next();
            _sb.Append("<p:par><p:cTn id=\"").Append(groupId).Append("\" fill=\"hold\"><p:stCondLst><p:cond delay=\"indefinite\"/><p:cond evt=\"onBegin\" delay=\"0\"><p:tn val=\"").Append(mainId).Append("\"/></p:cond></p:stCondLst><p:childTnLst>");
            var innerId = Next();
            _sb.Append("<p:par><p:cTn id=\"").Append(innerId).Append("\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>");

            var first = true;
            for (var i = 0; i < rows.Count; i++)
            {
                if (rows[i].Body is { } body)
                {
                    AppendEntrance(body, "wipe(right)", 22, 2, i * 55, 480, first ? "afterEffect" : "withEffect");
                    first = false;
                }
            }

            for (var i = 0; i < rows.Count; i++)
            {
                var delay = i * 55 + 260;
                if (rows[i].IdleLabel is { } label)
                {
                    AppendEntrance(label, "fade", 10, 0, delay, 260, "withEffect");
                }

                if (rows[i].IdleValue is { } value)
                {
                    AppendEntrance(value, "fade", 10, 0, delay, 260, "withEffect");
                }
            }

            _sb.Append("</p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn>");
            _sb.Append("<p:prevCondLst><p:cond evt=\"onPrev\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:prevCondLst><p:nextCondLst><p:cond evt=\"onNext\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:nextCondLst></p:seq>");
        }

        private void AppendInteractiveSequence(PptxNode trigger, Action<StringBuilder> writeEffects)
        {
            var seqId = Next();
            _sb.Append("<p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"").Append(seqId).Append("\" restart=\"whenNotActive\" fill=\"hold\" evtFilter=\"cancelBubble\" nodeType=\"interactiveSeq\">");
            _sb.Append("<p:stCondLst><p:cond evt=\"onClick\" delay=\"0\"><p:tgtEl><p:spTgt spid=\"").Append(trigger.Id).Append("\"/></p:tgtEl></p:cond></p:stCondLst>");
            _sb.Append("<p:endSync evt=\"end\" delay=\"0\"><p:rtn val=\"all\"/></p:endSync><p:childTnLst>");
            for (var step = 0; step < ClickStepsPerTrigger; step++)
            {
                var stepId = Next();
                var innerId = Next();
                _sb.Append("<p:par><p:cTn id=\"").Append(stepId).Append("\" fill=\"hold\"><p:stCondLst><p:cond delay=\"").Append(step == 0 ? "0" : "indefinite").Append("\"/></p:stCondLst><p:childTnLst>");
                _sb.Append("<p:par><p:cTn id=\"").Append(innerId).Append("\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>");
                _stepFirst = true;
                writeEffects(_sb);
                _sb.Append("</p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par>");
            }

            _sb.Append("</p:childTnLst></p:cTn>");
            _sb.Append("<p:nextCondLst><p:cond evt=\"onClick\" delay=\"0\"><p:tgtEl><p:spTgt spid=\"").Append(trigger.Id).Append("\"/></p:tgtEl></p:cond></p:nextCondLst></p:seq>");
        }

        private void AppendActivateRow(StringBuilder sb, RowState active, IReadOnlyList<RowState> rows)
        {
            // Deactivate every other row first, then bring the clicked row forward and dim the rest.
            foreach (var other in rows)
            {
                if (other.Row == active.Row)
                {
                    continue;
                }

                if (other.Band is { } band)
                {
                    AppendExitFade(sb, band, 140);
                }

                if (other.Card is { } card)
                {
                    AppendExitFade(sb, card, 140);
                }

                if (other.HoverLabel is { } hoverLabel)
                {
                    AppendDisappear(sb, hoverLabel);
                }

                if (other.IdleLabel is { } idleLabel)
                {
                    AppendAppear(sb, idleLabel);
                }

                if (other.HoverValue is { } hoverValue)
                {
                    AppendDisappear(sb, hoverValue);
                }

                if (other.IdleValue is { } idleValue)
                {
                    AppendAppear(sb, idleValue);
                }

                if (other.Body is { } body)
                {
                    AppendOpacity(body, DimOpacity, 180);
                }
            }

            if (active.Band is { } activeBand)
            {
                AppendEntrance(activeBand, "fade", 10, 0, 0, 160, "clickEffect");
            }

            if (active.Card is { } activeCard)
            {
                AppendEntrance(activeCard, "fade", 10, 0, 0, 200, "clickEffect");
            }

            if (active.IdleLabel is { } activeIdleLabel)
            {
                AppendDisappear(sb, activeIdleLabel);
            }

            if (active.HoverLabel is { } activeHoverLabel)
            {
                AppendAppear(sb, activeHoverLabel);
            }

            if (active.IdleValue is { } activeIdleValue)
            {
                AppendDisappear(sb, activeIdleValue);
            }

            if (active.HoverValue is { } activeHoverValue)
            {
                AppendAppear(sb, activeHoverValue);
            }

            if (active.Body is { } activeBody)
            {
                AppendOpacity(activeBody, 1d, 180);
            }
        }

        private void AppendDeactivateAll(StringBuilder sb, IReadOnlyList<RowState> rows)
        {
            foreach (var row in rows)
            {
                if (row.Band is { } band)
                {
                    AppendExitFade(sb, band, 140);
                }

                if (row.Card is { } card)
                {
                    AppendExitFade(sb, card, 140);
                }

                if (row.HoverLabel is { } hoverLabel)
                {
                    AppendDisappear(sb, hoverLabel);
                }

                if (row.IdleLabel is { } idleLabel)
                {
                    AppendAppear(sb, idleLabel);
                }

                if (row.HoverValue is { } hoverValue)
                {
                    AppendDisappear(sb, hoverValue);
                }

                if (row.IdleValue is { } idleValue)
                {
                    AppendAppear(sb, idleValue);
                }

                if (row.Body is { } body)
                {
                    AppendOpacity(body, 1d, 180);
                }
            }
        }

        private void AppendEntrance(PptxNode target, string filter, int presetId, int presetSubtype, int delayMs, int durationMs, string nodeType)
        {
            var isShape = target is PptxShapeNode;
            var id = Next();
            _sb.Append("<p:par><p:cTn id=\"").Append(id).Append("\" presetID=\"").Append(presetId).Append("\" presetClass=\"entr\" presetSubtype=\"").Append(presetSubtype)
                .Append("\" fill=\"hold\"").Append(isShape ? " grpId=\"0\"" : string.Empty).Append(" nodeType=\"").Append(nodeType == "clickEffect" ? TakeNodeType() : nodeType)
                .Append("\"><p:stCondLst><p:cond delay=\"").Append(delayMs).Append("\"/></p:stCondLst><p:childTnLst>");
            var setVisibleId = Next();
            _sb.Append("<p:set><p:cBhvr><p:cTn id=\"").Append(setVisibleId).Append("\" dur=\"1\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"").Append(target.Id)
                .Append("\"/></p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"visible\"/></p:to></p:set>");
            var effectId = Next();
            _sb.Append("<p:animEffect transition=\"in\" filter=\"").Append(filter).Append("\"><p:cBhvr><p:cTn id=\"").Append(effectId).Append("\" dur=\"").Append(durationMs)
                .Append("\"/><p:tgtEl><p:spTgt spid=\"").Append(target.Id).Append("\"/></p:tgtEl></p:cBhvr></p:animEffect>");
            if (target.Parked)
            {
                AppendMotion(target, durationMs);
            }

            _sb.Append("</p:childTnLst></p:cTn></p:par>");
            if (isShape)
            {
                RegisterBuild(target.Id, 0);
            }
        }

        private void AppendExitFade(StringBuilder sb, PptxNode target, int durationMs)
        {
            var isShape = target is PptxShapeNode;
            var id = Next();
            sb.Append("<p:par><p:cTn id=\"").Append(id).Append("\" presetID=\"10\" presetClass=\"exit\" presetSubtype=\"0\" fill=\"hold\"").Append(isShape ? " grpId=\"0\"" : string.Empty)
                .Append(" nodeType=\"").Append(TakeNodeType()).Append("\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>");
            var effectId = Next();
            sb.Append("<p:animEffect transition=\"out\" filter=\"fade\"><p:cBhvr><p:cTn id=\"").Append(effectId).Append("\" dur=\"").Append(durationMs).Append("\"/><p:tgtEl><p:spTgt spid=\"").Append(target.Id)
                .Append("\"/></p:tgtEl></p:cBhvr></p:animEffect>");
            var hideId = Next();
            sb.Append("<p:set><p:cBhvr><p:cTn id=\"").Append(hideId).Append("\" dur=\"1\" fill=\"hold\"><p:stCondLst><p:cond delay=\"").Append(Math.Max(0, durationMs - 1)).Append("\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"").Append(target.Id)
                .Append("\"/></p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"hidden\"/></p:to></p:set>");
            sb.Append("</p:childTnLst></p:cTn></p:par>");
            if (isShape)
            {
                RegisterBuild(target.Id, 0);
            }
        }

        private void AppendAppear(StringBuilder sb, PptxNode target)
        {
            var isShape = target is PptxShapeNode;
            var id = Next();
            sb.Append("<p:par><p:cTn id=\"").Append(id).Append("\" presetID=\"1\" presetClass=\"entr\" presetSubtype=\"0\" fill=\"hold\"").Append(isShape ? " grpId=\"0\"" : string.Empty)
                .Append(" nodeType=\"").Append(TakeNodeType()).Append("\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>");
            var setId = Next();
            sb.Append("<p:set><p:cBhvr><p:cTn id=\"").Append(setId).Append("\" dur=\"1\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"").Append(target.Id)
                .Append("\"/></p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"visible\"/></p:to></p:set>");
            if (target.Parked)
            {
                AppendMotion(target, 140);
            }

            sb.Append("</p:childTnLst></p:cTn></p:par>");
            if (isShape)
            {
                RegisterBuild(target.Id, 0);
            }
        }

        /// <summary>Slides a parked hover layer from below the slide back to its resting position.</summary>
        private void AppendMotion(PptxNode target, int durationMs)
        {
            if (Math.Abs(MotionFraction) < 1e-6d)
            {
                return;
            }

            var motionId = Next();
            _sb.Append("<p:animMotion origin=\"layout\" path=\"M 0 0 L 0 ").Append(F(MotionFraction)).Append("\" pathEditMode=\"relative\" ptsTypes=\"\"><p:cBhvr><p:cTn id=\"").Append(motionId)
                .Append("\" dur=\"").Append(durationMs).Append("\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"").Append(target.Id)
                .Append("\"/></p:tgtEl><p:attrNameLst><p:attrName>ppt_x</p:attrName><p:attrName>ppt_y</p:attrName></p:attrNameLst></p:cBhvr></p:animMotion>");
        }

        private void AppendDisappear(StringBuilder sb, PptxNode target)
        {
            var isShape = target is PptxShapeNode;
            var id = Next();
            sb.Append("<p:par><p:cTn id=\"").Append(id).Append("\" presetID=\"1\" presetClass=\"exit\" presetSubtype=\"0\" fill=\"hold\"").Append(isShape ? " grpId=\"0\"" : string.Empty)
                .Append(" nodeType=\"").Append(TakeNodeType()).Append("\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>");
            var setId = Next();
            sb.Append("<p:set><p:cBhvr><p:cTn id=\"").Append(setId).Append("\" dur=\"1\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"").Append(target.Id)
                .Append("\"/></p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"hidden\"/></p:to></p:set>");
            sb.Append("</p:childTnLst></p:cTn></p:par>");
            if (isShape)
            {
                RegisterBuild(target.Id, 0);
            }
        }

        private void AppendOpacity(PptxNode target, double opacity, int durationMs)
        {
            var isShape = target is PptxShapeNode;
            var id = Next();
            _sb.Append("<p:par><p:cTn id=\"").Append(id).Append("\" presetID=\"9\" presetClass=\"emph\" presetSubtype=\"0\"").Append(isShape ? " grpId=\"0\"" : string.Empty)
                .Append(" nodeType=\"").Append(TakeNodeType()).Append("\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>");
            var setId = Next();
            _sb.Append("<p:set><p:cBhvr><p:cTn id=\"").Append(setId).Append("\" dur=\"").Append(durationMs).Append("\"/><p:tgtEl><p:spTgt spid=\"").Append(target.Id)
                .Append("\"/></p:tgtEl><p:attrNameLst><p:attrName>style.opacity</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"").Append(F(opacity)).Append("\"/></p:to></p:set>");
            var effectId = Next();
            _sb.Append("<p:animEffect filter=\"image\" prLst=\"opacity: 0.5\"><p:cBhvr rctx=\"IE\"><p:cTn id=\"").Append(effectId).Append("\" dur=\"").Append(durationMs).Append("\"/><p:tgtEl><p:spTgt spid=\"").Append(target.Id)
                .Append("\"/></p:tgtEl></p:cBhvr></p:animEffect>");
            _sb.Append("</p:childTnLst></p:cTn></p:par>");
            if (isShape)
            {
                RegisterBuild(target.Id, 0);
            }
        }

        private string TakeNodeType()
        {
            var nodeType = _stepFirst ? "clickEffect" : "withEffect";
            _stepFirst = false;
            return nodeType;
        }

        private void RegisterBuild(int spid, int grpId)
        {
            if (_buildSet.Add((spid, grpId)))
            {
                _builds.Add((spid, grpId));
            }
        }

        private int Next() => _nextId++;
    }

    // ------------------------------------------------------------------ package assembly

    private static byte[] Pack(double widthPx, double heightPx, string slideXml, ChartExportInfo info)
    {
        var slideCx = Math.Max(1L, Px(widthPx));
        var slideCy = Math.Max(1L, Px(heightPx));
        var created = info.GeneratedAt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(zip, "[Content_Types].xml", ContentTypesXml);
            AddEntry(zip, "_rels/.rels", RootRelsXml);
            AddEntry(zip, "docProps/core.xml", BuildCoreXml(info, created));
            AddEntry(zip, "docProps/app.xml", AppXml);
            AddEntry(zip, "ppt/presentation.xml", BuildPresentationXml(slideCx, slideCy));
            AddEntry(zip, "ppt/_rels/presentation.xml.rels", PresentationRelsXml);
            AddEntry(zip, "ppt/presProps.xml", PresPropsXml);
            AddEntry(zip, "ppt/viewProps.xml", ViewPropsXml);
            AddEntry(zip, "ppt/tableStyles.xml", TableStylesXml);
            AddEntry(zip, "ppt/theme/theme1.xml", ThemeXml);
            AddEntry(zip, "ppt/slideMasters/slideMaster1.xml", SlideMasterXml);
            AddEntry(zip, "ppt/slideMasters/_rels/slideMaster1.xml.rels", SlideMasterRelsXml);
            AddEntry(zip, "ppt/slideLayouts/slideLayout1.xml", SlideLayoutXml);
            AddEntry(zip, "ppt/slideLayouts/_rels/slideLayout1.xml.rels", SlideLayoutRelsXml);
            AddEntry(zip, "ppt/slides/slide1.xml", slideXml);
            AddEntry(zip, "ppt/slides/_rels/slide1.xml.rels", SlideRelsXml);
        }

        return stream.ToArray();
    }

    private static void AddEntry(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var entryStream = entry.Open();
        using var writer = new StreamWriter(entryStream, new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string BuildCoreXml(ChartExportInfo info, string created)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        sb.Append("<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:dcmitype=\"http://purl.org/dc/dcmitype/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">");
        sb.Append("<dc:title>").Append(EscapeText(info.Title)).Append("</dc:title>");
        sb.Append("<dc:creator>临床统计图表工作台</dc:creator><cp:lastModifiedBy>临床统计图表工作台</cp:lastModifiedBy>");
        sb.Append("<dcterms:created xsi:type=\"dcterms:W3CDTF\">").Append(created).Append("</dcterms:created>");
        sb.Append("<dcterms:modified xsi:type=\"dcterms:W3CDTF\">").Append(created).Append("</dcterms:modified>");
        sb.Append("</cp:coreProperties>");
        return sb.ToString();
    }

    private static string BuildPresentationXml(long slideCx, long slideCy)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        sb.Append("<p:presentation xmlns:a=\"").Append(NsA).Append("\" xmlns:r=\"").Append(NsR).Append("\" xmlns:p=\"").Append(NsP).Append("\">");
        sb.Append("<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>");
        sb.Append("<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId2\"/></p:sldIdLst>");
        sb.Append("<p:sldSz cx=\"").Append(slideCx).Append("\" cy=\"").Append(slideCy).Append("\"/>");
        sb.Append("<p:notesSz cx=\"6858000\" cy=\"9144000\"/>");
        sb.Append("<p:defaultTextStyle><a:defPPr><a:defRPr lang=\"zh-CN\"/></a:defPPr><a:lvl1pPr marL=\"0\" algn=\"l\" defTabSz=\"914400\" rtl=\"0\" eaLnBrk=\"1\" latinLnBrk=\"0\" hangingPunct=\"1\"><a:defRPr sz=\"1800\" kern=\"1200\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mn-lt\"/><a:ea typeface=\"+mn-ea\"/><a:cs typeface=\"+mn-cs\"/></a:defRPr></a:lvl1pPr></p:defaultTextStyle>");
        sb.Append("</p:presentation>");
        return sb.ToString();
    }

    private const string ContentTypesXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
        + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
        + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
        + "<Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>"
        + "<Override PartName=\"/ppt/slideMasters/slideMaster1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml\"/>"
        + "<Override PartName=\"/ppt/slideLayouts/slideLayout1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml\"/>"
        + "<Override PartName=\"/ppt/slides/slide1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>"
        + "<Override PartName=\"/ppt/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>"
        + "<Override PartName=\"/ppt/presProps.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presProps+xml\"/>"
        + "<Override PartName=\"/ppt/viewProps.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.viewProps+xml\"/>"
        + "<Override PartName=\"/ppt/tableStyles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.tableStyles+xml\"/>"
        + "<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>"
        + "<Override PartName=\"/docProps/app.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.extended-properties+xml\"/>"
        + "</Types>";

    private const string RootRelsXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/>"
        + "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>"
        + "<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties\" Target=\"docProps/app.xml\"/>"
        + "</Relationships>";

    private const string PresentationRelsXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster\" Target=\"slideMasters/slideMaster1.xml\"/>"
        + "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide1.xml\"/>"
        + "<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/presProps\" Target=\"presProps.xml\"/>"
        + "<Relationship Id=\"rId4\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/viewProps\" Target=\"viewProps.xml\"/>"
        + "<Relationship Id=\"rId5\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme\" Target=\"theme/theme1.xml\"/>"
        + "<Relationship Id=\"rId6\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/tableStyles\" Target=\"tableStyles.xml\"/>"
        + "</Relationships>";

    private const string SlideRelsXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/>"
        + "</Relationships>";

    private const string SlideMasterRelsXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/>"
        + "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme\" Target=\"../theme/theme1.xml\"/>"
        + "</Relationships>";

    private const string SlideLayoutRelsXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster\" Target=\"../slideMasters/slideMaster1.xml\"/>"
        + "</Relationships>";

    private const string AppXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">"
        + "<Application>临床统计图表工作台</Application><PresentationFormat>自定义</PresentationFormat><Slides>1</Slides><Notes>0</Notes><HiddenSlides>0</HiddenSlides><MMClips>0</MMClips>"
        + "<ScaleCrop>false</ScaleCrop><LinksUpToDate>false</LinksUpToDate><SharedDoc>false</SharedDoc><HyperlinksChanged>false</HyperlinksChanged><AppVersion>16.0000</AppVersion></Properties>";

    private const string PresPropsXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<p:presentationPr xmlns:a=\"" + NsA + "\" xmlns:r=\"" + NsR + "\" xmlns:p=\"" + NsP + "\"/>";

    private const string ViewPropsXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<p:viewPr xmlns:a=\"" + NsA + "\" xmlns:r=\"" + NsR + "\" xmlns:p=\"" + NsP + "\">"
        + "<p:normalViewPr><p:restoredLeft sz=\"15620\"/><p:restoredTop sz=\"94660\"/></p:normalViewPr>"
        + "<p:slideViewPr><p:cSldViewPr snapToGrid=\"0\"><p:cViewPr varScale=\"1\"><p:scale><a:sx n=\"100\" d=\"100\"/><a:sy n=\"100\" d=\"100\"/></p:scale><p:origin x=\"0\" y=\"0\"/></p:cViewPr><p:guideLst/></p:cSldViewPr></p:slideViewPr>"
        + "<p:notesTextViewPr><p:cViewPr><p:scale><a:sx n=\"1\" d=\"1\"/><a:sy n=\"1\" d=\"1\"/></p:scale><p:origin x=\"0\" y=\"0\"/></p:cViewPr></p:notesTextViewPr>"
        + "<p:gridSpacing cx=\"76200\" cy=\"76200\"/></p:viewPr>";

    private const string TableStylesXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<a:tblStyleLst xmlns:a=\"" + NsA + "\" def=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\"/>";

    private const string ThemeXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<a:theme xmlns:a=\"" + NsA + "\" name=\"StatFigure\"><a:themeElements>"
        + "<a:clrScheme name=\"StatFigure\">"
        + "<a:dk1><a:srgbClr val=\"0F172A\"/></a:dk1><a:lt1><a:srgbClr val=\"FFFFFF\"/></a:lt1>"
        + "<a:dk2><a:srgbClr val=\"1E293B\"/></a:dk2><a:lt2><a:srgbClr val=\"F1F5F9\"/></a:lt2>"
        + "<a:accent1><a:srgbClr val=\"2563EB\"/></a:accent1><a:accent2><a:srgbClr val=\"0D9488\"/></a:accent2>"
        + "<a:accent3><a:srgbClr val=\"F59E0B\"/></a:accent3><a:accent4><a:srgbClr val=\"7C3AED\"/></a:accent4>"
        + "<a:accent5><a:srgbClr val=\"EC4899\"/></a:accent5><a:accent6><a:srgbClr val=\"64748B\"/></a:accent6>"
        + "<a:hlink><a:srgbClr val=\"2563EB\"/></a:hlink><a:folHlink><a:srgbClr val=\"7C3AED\"/></a:folHlink></a:clrScheme>"
        + "<a:fontScheme name=\"StatFigure\">"
        + "<a:majorFont><a:latin typeface=\"Microsoft YaHei UI\"/><a:ea typeface=\"Microsoft YaHei UI\"/><a:cs typeface=\"\"/></a:majorFont>"
        + "<a:minorFont><a:latin typeface=\"Microsoft YaHei UI\"/><a:ea typeface=\"Microsoft YaHei UI\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme>"
        + "<a:fmtScheme name=\"StatFigure\">"
        + "<a:fillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:fillStyleLst>"
        + "<a:lnStyleLst>"
        + "<a:ln w=\"6350\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:prstDash val=\"solid\"/><a:miter lim=\"800000\"/></a:ln>"
        + "<a:ln w=\"12700\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:prstDash val=\"solid\"/><a:miter lim=\"800000\"/></a:ln>"
        + "<a:ln w=\"19050\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:prstDash val=\"solid\"/><a:miter lim=\"800000\"/></a:ln></a:lnStyleLst>"
        + "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>"
        + "<a:bgFillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:bgFillStyleLst>"
        + "</a:fmtScheme></a:themeElements><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>";

    private const string SlideMasterXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<p:sldMaster xmlns:a=\"" + NsA + "\" xmlns:r=\"" + NsR + "\" xmlns:p=\"" + NsP + "\">"
        + "<p:cSld><p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>"
        + "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr></p:spTree></p:cSld>"
        + "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
        + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst>"
        + "<p:txStyles>"
        + "<p:titleStyle><a:lvl1pPr algn=\"l\" defTabSz=\"914400\" rtl=\"0\" eaLnBrk=\"1\" latinLnBrk=\"0\" hangingPunct=\"1\"><a:defRPr sz=\"3200\" kern=\"1200\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mj-lt\"/><a:ea typeface=\"+mj-ea\"/><a:cs typeface=\"+mj-cs\"/></a:defRPr></a:lvl1pPr></p:titleStyle>"
        + "<p:bodyStyle><a:lvl1pPr marL=\"0\" algn=\"l\" defTabSz=\"914400\" rtl=\"0\" eaLnBrk=\"1\" latinLnBrk=\"0\" hangingPunct=\"1\"><a:defRPr sz=\"1800\" kern=\"1200\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mn-lt\"/><a:ea typeface=\"+mn-ea\"/><a:cs typeface=\"+mn-cs\"/></a:defRPr></a:lvl1pPr></p:bodyStyle>"
        + "<p:otherStyle><a:defPPr><a:defRPr lang=\"zh-CN\"/></a:defPPr><a:lvl1pPr marL=\"0\" algn=\"l\" defTabSz=\"914400\" rtl=\"0\" eaLnBrk=\"1\" latinLnBrk=\"0\" hangingPunct=\"1\"><a:defRPr sz=\"1800\" kern=\"1200\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mn-lt\"/><a:ea typeface=\"+mn-ea\"/><a:cs typeface=\"+mn-cs\"/></a:defRPr></a:lvl1pPr></p:otherStyle>"
        + "</p:txStyles></p:sldMaster>";

    private const string SlideLayoutXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<p:sldLayout xmlns:a=\"" + NsA + "\" xmlns:r=\"" + NsR + "\" xmlns:p=\"" + NsP + "\" type=\"blank\" preserve=\"1\">"
        + "<p:cSld name=\"空白\"><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr></p:spTree></p:cSld>"
        + "<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>";
}
