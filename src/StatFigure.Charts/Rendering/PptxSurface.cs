using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace StatFigure.Charts.Rendering;

/// <summary>Kind of a recorded PowerPoint shape.</summary>
public enum PptxShapeKind
{
    Rectangle,
    Ellipse,
    Line,
    Path,
    Text,
}

/// <summary>Base node of the slide scene recorded by <see cref="PptxChartSurface"/>.</summary>
public abstract class PptxNode
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Innermost <c>class</c> hook (for example <c>sf-band</c>, <c>sf-body</c>, <c>sf-lid</c>).</summary>
    public string? Class { get; set; }

    public int? Row { get; set; }

    public int? MarkerIndex { get; set; }

    /// <summary>True when the element was tagged <c>display="none"</c> (pre-rendered hover variants).</summary>
    public bool Hidden { get; set; }

    /// <summary>True for invisible reference elements such as the SVG <c>sf-ref</c> transform probe.</summary>
    public bool Reference { get; set; }

    public double Opacity { get; set; } = 1d;

    /// <summary>Card width carried by <c>data-sf-w</c> on tooltip groups.</summary>
    public double TagWidth { get; set; }

    /// <summary>Card height carried by <c>data-sf-h</c> on tooltip groups.</summary>
    public double TagHeight { get; set; }

    /// <summary>
    /// True for hover-only layers (highlight band, detail card, hover labels) that the exporter parks below the slide
    /// so the slide canvas stays clean in edit view and the slideshow starts without them; trigger animations move
    /// them into place when a row is clicked.
    /// </summary>
    public bool Parked { get; set; }
}

/// <summary>A PowerPoint group shape (<c>p:grpSp</c>) wrapping several child shapes.</summary>
public sealed class PptxGroupNode : PptxNode
{
    public List<PptxNode> Children { get; } = [];
}

/// <summary>A single native PowerPoint shape or text box.</summary>
public sealed class PptxShapeNode : PptxNode
{
    public PptxShapeKind Kind { get; init; }

    /// <summary>Axis-aligned bounding box in slide pixels (before rotation about its centre).</summary>
    public Rect Bounds { get; set; }

    public double RotationDegrees { get; set; }

    public bool FlipHorizontal { get; set; }

    public bool FlipVertical { get; set; }

    public double CornerRadius { get; set; }

    public Point LineStart { get; set; }

    public Point LineEnd { get; set; }

    public IReadOnlyList<ChartPathCommand>? PathCommands { get; set; }

    public bool PathFilled { get; set; }

    public Color? FillColor { get; set; }

    public double FillAlpha { get; set; }

    public Color? StrokeColor { get; set; }

    public double StrokeAlpha { get; set; }

    public double StrokeWidth { get; set; }

    public bool StrokeDashed { get; set; }

    public bool StrokeDotted { get; set; }

    public bool StrokeRoundCap { get; set; }

    public bool StrokeRoundJoin { get; set; }

    public BoxShadow? Shadow { get; set; }

    public double ShadowAlpha { get; set; }

    // Text-only members.
    public string? Text { get; set; }

    public double FontSize { get; set; }

    public bool Bold { get; set; }

    public Color TextColor { get; set; }

    public double TextAlpha { get; set; }

    public string FontFamily { get; set; } = "Microsoft YaHei UI";

    public double TextWidth { get; set; }

    public double TextHeight { get; set; }
}

/// <summary>
/// PowerPoint backend for <see cref="IChartSurface"/>. Records the same drawing calls as the on-screen renderer
/// (and the SVG exporter) as native PowerPoint shapes and text boxes, keeping the interactive <c>sf-*</c> class
/// hooks so the PPTX exporter can rebuild hover behaviour as PowerPoint trigger animations.
/// </summary>
public sealed class PptxChartSurface : IChartSurface, IInteractiveSurface
{
    private const string DefaultFontFamily = "Microsoft YaHei UI";

    private readonly Stack<Frame> _frames = new();
    private readonly List<PptxNode> _nodes = [];

    public PptxChartSurface(double width, double height)
    {
        Width = width;
        Height = height;
        _frames.Push(new Frame
        {
            Sink = _nodes,
            Matrix = Matrix.Identity,
            Opacity = 1d,
        });
    }

    public double Width { get; }

    public double Height { get; }

    public IReadOnlyList<PptxNode> Nodes => _nodes;

    public IDisposable PushOpacity(double opacity)
    {
        var parent = _frames.Peek();
        _frames.Push(new Frame
        {
            Sink = parent.Sink,
            Group = parent.Group,
            Class = parent.Class,
            Row = parent.Row,
            MarkerIndex = parent.MarkerIndex,
            Hidden = parent.Hidden,
            Reference = parent.Reference,
            Matrix = parent.Matrix,
            Opacity = parent.Opacity * Math.Clamp(opacity, 0d, 1d),
        });
        return new PopScope(this);
    }

    public IDisposable PushClip(Rect rect)
    {
        // Charts are exported at full reveal, where the clip rectangles are wider than the plotted content, so the
        // clip can be ignored without changing the visual result.
        return new NoopScope();
    }

    public IDisposable PushTransform(Matrix matrix)
    {
        var parent = _frames.Peek();
        _frames.Push(new Frame
        {
            Sink = parent.Sink,
            Group = parent.Group,
            Class = parent.Class,
            Row = parent.Row,
            MarkerIndex = parent.MarkerIndex,
            Hidden = parent.Hidden,
            Reference = parent.Reference,
            Matrix = matrix * parent.Matrix,
            Opacity = parent.Opacity,
        });
        return new PopScope(this);
    }

    public IDisposable PushAttributeGroup(string attributes)
    {
        var attrs = ParseAttributes(attributes);
        var parent = _frames.Peek();
        attrs.TryGetValue("class", out var cls);
        var frame = new Frame
        {
            Sink = parent.Sink,
            Group = parent.Group,
            Class = cls ?? parent.Class,
            Row = ParseInt(attrs, "data-sf-row") ?? parent.Row,
            MarkerIndex = ParseInt(attrs, "data-sf-marker") ?? parent.MarkerIndex,
            Hidden = parent.Hidden || IsHidden(attrs),
            Reference = parent.Reference || cls == "sf-ref" || IsFullyTransparent(attrs),
            Matrix = parent.Matrix,
            Opacity = parent.Opacity,
        };

        if (cls is "sf-body" or "sf-tip-subject" or "sf-tip-marker")
        {
            var group = new PptxGroupNode
            {
                Class = cls,
                Row = frame.Row,
                MarkerIndex = frame.MarkerIndex,
                Hidden = frame.Hidden,
                Reference = frame.Reference,
                Opacity = parent.Opacity,
                TagWidth = ParseDouble(attrs, "data-sf-w") ?? 0d,
                TagHeight = ParseDouble(attrs, "data-sf-h") ?? 0d,
            };
            parent.Sink.Add(group);
            frame.Sink = group.Children;
            frame.Group = group;
        }

        _frames.Push(frame);
        return new PopScope(this);
    }

    public void DrawLine(IPen pen, Point start, Point end)
    {
        if (pen.Thickness <= 0d || !TryResolveBrush(pen.Brush, CurrentOpacity, out var strokeColor, out var strokeAlpha))
        {
            return;
        }

        var frame = _frames.Peek();
        var p1 = Transform(frame.Matrix, start);
        var p2 = Transform(frame.Matrix, end);
        var scale = ScaleOf(frame.Matrix);
        var left = Math.Min(p1.X, p2.X);
        var top = Math.Min(p1.Y, p2.Y);
        var width = Math.Abs(p2.X - p1.X);
        var height = Math.Abs(p2.Y - p1.Y);
        var node = Add(new PptxShapeNode
        {
            Kind = PptxShapeKind.Line,
            Bounds = new Rect(left, top, Math.Max(width, 0.01d), Math.Max(height, 0.01d)),
            LineStart = p1,
            LineEnd = p2,
            FlipHorizontal = p2.X < p1.X,
            FlipVertical = p2.Y < p1.Y,
            StrokeColor = strokeColor,
            StrokeAlpha = strokeAlpha,
            StrokeWidth = pen.Thickness * scale,
            StrokeDashed = pen.DashStyle is { Dashes.Count: > 0 } dash && dash.Dashes[0] > 1.2d,
            StrokeDotted = pen.DashStyle is { Dashes.Count: > 0 } dot && dot.Dashes[0] <= 1.2d,
            StrokeRoundCap = pen.LineCap == PenLineCap.Round,
            StrokeRoundJoin = pen.LineJoin == PenLineJoin.Round,
        });
        _ = node;
    }

    public void DrawRectangle(IBrush? fill, IPen? pen, RoundedRect rect, BoxShadows shadows = default)
    {
        var r = rect.Rect;
        if (r.Width <= 0d || r.Height <= 0d)
        {
            return;
        }

        var frame = _frames.Peek();
        var matrix = frame.Matrix;
        var rotation = RotationOf(matrix);
        var scaleX = ScaleXOf(matrix);
        var scaleY = ScaleYOf(matrix);
        var center = Transform(matrix, new Point(r.X + r.Width / 2d, r.Y + r.Height / 2d));
        var width = r.Width * scaleX;
        var height = r.Height * scaleY;
        var bounds = new Rect(center.X - width / 2d, center.Y - height / 2d, width, height);

        var hasFill = TryResolveBrush(fill, CurrentOpacity, out var fillColor, out var fillAlpha);
        Color strokeColor = default;
        var strokeAlpha = 0d;
        var hasStroke = pen is { Thickness: > 0d } && TryResolveBrush(pen.Brush, CurrentOpacity, out strokeColor, out strokeAlpha);
        if (!hasFill && !hasStroke)
        {
            return;
        }

        var node = new PptxShapeNode
        {
            Kind = PptxShapeKind.Rectangle,
            Bounds = bounds,
            RotationDegrees = rotation,
            CornerRadius = rect.RadiiTopLeft.X * scaleX,
            FillColor = hasFill ? fillColor : null,
            FillAlpha = hasFill ? fillAlpha : 0d,
            StrokeColor = hasStroke ? strokeColor : null,
            StrokeAlpha = hasStroke ? strokeAlpha : 0d,
            StrokeWidth = hasStroke ? pen!.Thickness * scaleX : 0d,
            StrokeDashed = hasStroke && pen!.DashStyle is { Dashes.Count: > 0 } dash && dash.Dashes[0] > 1.2d,
            StrokeDotted = hasStroke && pen!.DashStyle is { Dashes.Count: > 0 } dot && dot.Dashes[0] <= 1.2d,
            StrokeRoundCap = hasStroke && pen!.LineCap == PenLineCap.Round,
            StrokeRoundJoin = hasStroke && pen!.LineJoin == PenLineJoin.Round,
        };

        if (shadows.Count > 0)
        {
            var shadow = shadows[0];
            node.Shadow = shadow;
            node.ShadowAlpha = shadow.Color.A / 255d * CurrentOpacity;
        }

        Add(node);
    }

    public void DrawEllipse(IBrush? fill, IPen? pen, Point center, double radiusX, double radiusY)
    {
        if (radiusX <= 0d || radiusY <= 0d)
        {
            return;
        }

        var frame = _frames.Peek();
        var matrix = frame.Matrix;
        var rotation = RotationOf(matrix);
        var scaleX = ScaleXOf(matrix);
        var scaleY = ScaleYOf(matrix);
        var transformedCenter = Transform(matrix, center);
        var width = radiusX * 2d * scaleX;
        var height = radiusY * 2d * scaleY;

        var hasFill = TryResolveBrush(fill, CurrentOpacity, out var fillColor, out var fillAlpha);
        Color strokeColor = default;
        var strokeAlpha = 0d;
        var hasStroke = pen is { Thickness: > 0d } && TryResolveBrush(pen.Brush, CurrentOpacity, out strokeColor, out strokeAlpha);
        if (!hasFill && !hasStroke)
        {
            return;
        }

        Add(new PptxShapeNode
        {
            Kind = PptxShapeKind.Ellipse,
            Bounds = new Rect(transformedCenter.X - width / 2d, transformedCenter.Y - height / 2d, width, height),
            RotationDegrees = rotation,
            FillColor = hasFill ? fillColor : null,
            FillAlpha = hasFill ? fillAlpha : 0d,
            StrokeColor = hasStroke ? strokeColor : null,
            StrokeAlpha = hasStroke ? strokeAlpha : 0d,
            StrokeWidth = hasStroke ? pen!.Thickness * scaleX : 0d,
        });
    }

    public void DrawPath(ChartPath path, IBrush? fill, IPen? pen)
    {
        if (path.Commands.Count == 0)
        {
            return;
        }

        var frame = _frames.Peek();
        var matrix = frame.Matrix;
        var scale = ScaleOf(matrix);
        var commands = new List<ChartPathCommand>(path.Commands.Count);
        var minX = double.MaxValue;
        var minY = double.MaxValue;
        var maxX = double.MinValue;
        var maxY = double.MinValue;
        foreach (var command in path.Commands)
        {
            if (command.Kind == ChartPathCommandKind.Close)
            {
                commands.Add(command);
                continue;
            }

            var point = Transform(matrix, command.Point);
            minX = Math.Min(minX, point.X);
            minY = Math.Min(minY, point.Y);
            maxX = Math.Max(maxX, point.X);
            maxY = Math.Max(maxY, point.Y);
            commands.Add(new ChartPathCommand(command.Kind, point, command.Filled));
        }

        if (commands.Count == 0 || minX > maxX || minY > maxY)
        {
            return;
        }

        var hasFill = TryResolveBrush(fill, CurrentOpacity, out var fillColor, out var fillAlpha);
        Color strokeColor = default;
        var strokeAlpha = 0d;
        var hasStroke = pen is { Thickness: > 0d } && TryResolveBrush(pen.Brush, CurrentOpacity, out strokeColor, out strokeAlpha);
        if (!hasFill && !hasStroke)
        {
            return;
        }

        Add(new PptxShapeNode
        {
            Kind = PptxShapeKind.Path,
            Bounds = new Rect(minX, minY, Math.Max(maxX - minX, 0d), Math.Max(maxY - minY, 0d)),
            PathCommands = commands,
            PathFilled = hasFill,
            FillColor = hasFill ? fillColor : null,
            FillAlpha = hasFill ? fillAlpha : 0d,
            StrokeColor = hasStroke ? strokeColor : null,
            StrokeAlpha = hasStroke ? strokeAlpha : 0d,
            StrokeWidth = hasStroke ? pen!.Thickness * scale : 0d,
            StrokeRoundCap = hasStroke && pen!.LineCap == PenLineCap.Round,
            StrokeRoundJoin = hasStroke && pen!.LineJoin == PenLineJoin.Round,
        });
    }

    public void DrawText(ChartText text, Point origin) => EmitText(text, origin, null);

    public void DrawText(ChartText text, Point origin, string attributes) => EmitText(text, origin, attributes);

    public void AddDefinition(string definition)
    {
        // SVG-only filters/definitions (for example the tooltip drop shadow) are rebuilt natively in PowerPoint.
    }

    public void AppendMarkup(string markup)
    {
        // SVG-only embedded scripts have no PowerPoint equivalent; interactivity is rebuilt with trigger animations.
    }

    private double CurrentOpacity => _frames.Peek().Opacity;

    private T Add<T>(T node)
        where T : PptxNode
    {
        var frame = _frames.Peek();
        node.Class = frame.Class;
        node.Row = frame.Row;
        node.MarkerIndex = frame.MarkerIndex;
        node.Hidden = frame.Hidden;
        node.Reference = frame.Reference;
        node.Opacity = frame.Opacity;
        frame.Sink.Add(node);
        return node;
    }

    private void EmitText(ChartText text, Point origin, string? attributes)
    {
        if (string.IsNullOrEmpty(text.Text))
        {
            return;
        }

        var frame = _frames.Peek();
        var attrs = attributes is null ? null : ParseAttributes(attributes);
        var cls = attrs is not null && attrs.TryGetValue("class", out var attrClass) ? attrClass : frame.Class;
        var row = attrs is not null && ParseInt(attrs, "data-sf-row") is { } attrRow ? attrRow : frame.Row;
        var hidden = frame.Hidden || (attrs is not null && IsHidden(attrs));

        if (text.Lines is { Count: > 0 } lines)
        {
            foreach (var line in lines)
            {
                if (string.IsNullOrEmpty(line.Text))
                {
                    continue;
                }

                EmitTextLine(text, line.Text, new Point(origin.X, origin.Y + line.Top), line.Width, line.Height, cls, row, hidden);
            }

            return;
        }

        EmitTextLine(text, text.Text, origin, text.Width, text.Height, cls, row, hidden);
    }

    private void EmitTextLine(
        ChartText text,
        string content,
        Point topLeft,
        double width,
        double height,
        string? cls,
        int? row,
        bool hidden)
    {
        var frame = _frames.Peek();
        var matrix = frame.Matrix;
        var rotation = RotationOf(matrix);
        var scaleX = ScaleXOf(matrix);
        var scaleY = ScaleYOf(matrix);
        var scaledWidth = width * scaleX;
        var scaledHeight = height * scaleY;

        Rect bounds;
        if (Math.Abs(rotation) < 0.01d)
        {
            var position = Transform(matrix, topLeft);
            bounds = new Rect(position.X, position.Y, scaledWidth, scaledHeight);
            rotation = 0d;
        }
        else
        {
            var center = Transform(matrix, new Point(topLeft.X + width / 2d, topLeft.Y + height / 2d));
            bounds = new Rect(center.X - scaledWidth / 2d, center.Y - scaledHeight / 2d, scaledWidth, scaledHeight);
        }

        var node = new PptxShapeNode
        {
            Kind = PptxShapeKind.Text,
            Bounds = bounds,
            RotationDegrees = rotation,
            Text = content,
            FontSize = text.Size * scaleX,
            Bold = text.WeightNumber >= 600,
            TextColor = text.Color,
            TextAlpha = text.Color.A / 255d * frame.Opacity,
            FontFamily = ResolveFontFamily(text.FontFamilyName),
            TextWidth = scaledWidth,
            TextHeight = scaledHeight,
            Class = cls ?? frame.Class,
            Row = row ?? frame.Row,
            MarkerIndex = frame.MarkerIndex,
            Hidden = hidden,
            Reference = frame.Reference,
            Opacity = frame.Opacity,
        };
        frame.Sink.Add(node);
    }

    private static string ResolveFontFamily(string? family)
    {
        if (string.IsNullOrWhiteSpace(family) || family.StartsWith('$'))
        {
            return DefaultFontFamily;
        }

        return family;
    }

    private static bool TryResolveBrush(IBrush? brush, double opacity, out Color color, out double alpha)
    {
        if (brush is ISolidColorBrush solid)
        {
            var resolvedAlpha = solid.Color.A / 255d * solid.Opacity * opacity;
            if (resolvedAlpha > 0.0005d)
            {
                color = solid.Color;
                alpha = Math.Clamp(resolvedAlpha, 0d, 1d);
                return true;
            }
        }

        color = default;
        alpha = 0d;
        return false;
    }

    private static Point Transform(Matrix matrix, Point point)
        => new(
            point.X * matrix.M11 + point.Y * matrix.M21 + matrix.M31,
            point.X * matrix.M12 + point.Y * matrix.M22 + matrix.M32);

    private static double ScaleXOf(Matrix matrix) => Math.Sqrt(matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12);

    private static double ScaleYOf(Matrix matrix) => Math.Sqrt(matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22);

    private static double ScaleOf(Matrix matrix) => (ScaleXOf(matrix) + ScaleYOf(matrix)) / 2d;

    private static double RotationOf(Matrix matrix)
    {
        var degrees = Math.Atan2(matrix.M12, matrix.M11) * 180d / Math.PI;
        return Math.Abs(degrees) < 0.01d ? 0d : degrees;
    }

    private static Dictionary<string, string> ParseAttributes(string attributes)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var span = attributes.AsSpan();
        var i = 0;
        while (i < span.Length)
        {
            while (i < span.Length && char.IsWhiteSpace(span[i]))
            {
                i++;
            }

            var nameStart = i;
            while (i < span.Length && span[i] != '=' && !char.IsWhiteSpace(span[i]))
            {
                i++;
            }

            if (i >= span.Length || span[i] != '=')
            {
                break;
            }

            var name = span[nameStart..i].ToString();
            i++;
            if (i >= span.Length)
            {
                break;
            }

            if (span[i] == '"')
            {
                i++;
                var valueStart = i;
                while (i < span.Length && span[i] != '"')
                {
                    i++;
                }

                result[name] = span[valueStart..i].ToString();
                i++;
            }
            else
            {
                var valueStart = i;
                while (i < span.Length && !char.IsWhiteSpace(span[i]))
                {
                    i++;
                }

                result[name] = span[valueStart..i].ToString();
            }
        }

        return result;
    }

    private static bool IsHidden(Dictionary<string, string> attrs)
        => attrs.TryGetValue("display", out var display) && display.Equals("none", StringComparison.OrdinalIgnoreCase);

    private static bool IsFullyTransparent(Dictionary<string, string> attrs)
        => attrs.TryGetValue("opacity", out var opacity)
           && double.TryParse(opacity, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
           && value <= 0.0001d;

    private static int? ParseInt(Dictionary<string, string> attrs, string key)
        => attrs.TryGetValue(key, out var raw)
           && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private static double? ParseDouble(Dictionary<string, string> attrs, string key)
        => attrs.TryGetValue(key, out var raw)
           && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private sealed class Frame
    {
        public required List<PptxNode> Sink { get; set; }

        public PptxGroupNode? Group { get; set; }

        public string? Class { get; init; }

        public int? Row { get; init; }

        public int? MarkerIndex { get; init; }

        public bool Hidden { get; init; }

        public bool Reference { get; init; }

        public Matrix Matrix { get; init; }

        public double Opacity { get; init; }
    }

    private sealed class PopScope : IDisposable
    {
        private readonly PptxChartSurface _surface;
        private bool _disposed;

        public PopScope(PptxChartSurface surface)
        {
            _surface = surface;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _surface._frames.Pop();
        }
    }

    private sealed class NoopScope : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
