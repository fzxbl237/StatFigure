using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Media;

namespace StatFigure.Charts.Rendering;

/// <summary>
/// Vector SVG backend for <see cref="IChartSurface"/>. It records the same drawing calls the on-screen renderer
/// issues and serialises them as SVG elements, so exported charts match the live chart exactly.
/// </summary>
public sealed class SvgChartSurface : IChartSurface, IInteractiveSurface
{
    private const string FallbackFontStack = "'Microsoft YaHei UI', 'PingFang SC', 'Noto Sans CJK SC', 'Segoe UI', sans-serif";

    private readonly StringBuilder _body = new();
    private readonly List<string> _defs = [];
    private readonly List<string> _postamble = [];
    private readonly double _width;
    private readonly double _height;
    private int _clipCount;

    public SvgChartSurface(double width, double height)
    {
        _width = width;
        _height = height;
    }

    public IDisposable PushOpacity(double opacity)
    {
        _body.Append("<g opacity=\"").Append(F(opacity)).Append("\">");
        return new GroupScope(_body);
    }

    public IDisposable PushClip(Rect rect)
    {
        var id = "clip" + (++_clipCount).ToString(CultureInfo.InvariantCulture);
        _defs.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"<clipPath id=\"{id}\"><rect x=\"{F(rect.X)}\" y=\"{F(rect.Y)}\" width=\"{F(rect.Width)}\" height=\"{F(rect.Height)}\"/></clipPath>"));
        _body.Append("<g clip-path=\"url(#").Append(id).Append(")\">");
        return new GroupScope(_body);
    }

    public IDisposable PushTransform(Matrix matrix)
    {
        _body.Append("<g transform=\"matrix(")
            .Append(F6(matrix.M11)).Append(' ')
            .Append(F6(matrix.M12)).Append(' ')
            .Append(F6(matrix.M21)).Append(' ')
            .Append(F6(matrix.M22)).Append(' ')
            .Append(F6(matrix.M31)).Append(' ')
            .Append(F6(matrix.M32))
            .Append(")\">");
        return new GroupScope(_body);
    }

    public IDisposable PushAttributeGroup(string attributes)
    {
        _body.Append("<g ").Append(attributes).Append('>');
        return new GroupScope(_body);
    }

    public void DrawLine(IPen pen, Point start, Point end)
    {
        if (pen.Thickness <= 0d || pen.Brush is not ISolidColorBrush)
        {
            return;
        }

        _body.Append("<line x1=\"").Append(F(start.X))
            .Append("\" y1=\"").Append(F(start.Y))
            .Append("\" x2=\"").Append(F(end.X))
            .Append("\" y2=\"").Append(F(end.Y)).Append('"');
        AppendStroke(_body, pen);
        _body.Append("/>");
    }

    public void DrawRectangle(IBrush? fill, IPen? pen, RoundedRect rect, BoxShadows shadows = default)
    {
        var r = rect.Rect;
        if (r.Width <= 0d || r.Height <= 0d)
        {
            return;
        }

        _body.Append("<rect x=\"").Append(F(r.X))
            .Append("\" y=\"").Append(F(r.Y))
            .Append("\" width=\"").Append(F(r.Width))
            .Append("\" height=\"").Append(F(r.Height)).Append('"');

        var radius = rect.RadiiTopLeft.X;
        if (radius > 0d)
        {
            _body.Append(" rx=\"").Append(F(radius)).Append("\" ry=\"").Append(F(rect.RadiiTopLeft.Y)).Append('"');
        }

        AppendFill(_body, fill);
        AppendStroke(_body, pen);
        _body.Append("/>");
    }

    public void DrawEllipse(IBrush? fill, IPen? pen, Point center, double radiusX, double radiusY)
    {
        if (radiusX <= 0d || radiusY <= 0d)
        {
            return;
        }

        _body.Append("<ellipse cx=\"").Append(F(center.X))
            .Append("\" cy=\"").Append(F(center.Y))
            .Append("\" rx=\"").Append(F(radiusX))
            .Append("\" ry=\"").Append(F(radiusY)).Append('"');
        AppendFill(_body, fill);
        AppendStroke(_body, pen);
        _body.Append("/>");
    }

    public void DrawPath(ChartPath path, IBrush? fill, IPen? pen)
    {
        if (path.Commands.Count == 0)
        {
            return;
        }

        var data = new StringBuilder();
        foreach (var command in path.Commands)
        {
            switch (command.Kind)
            {
                case ChartPathCommandKind.MoveTo:
                    data.Append('M').Append(F(command.Point.X)).Append(' ').Append(F(command.Point.Y)).Append(' ');
                    break;
                case ChartPathCommandKind.LineTo:
                    data.Append('L').Append(F(command.Point.X)).Append(' ').Append(F(command.Point.Y)).Append(' ');
                    break;
                case ChartPathCommandKind.Close:
                    data.Append("Z ");
                    break;
            }
        }

        _body.Append("<path d=\"").Append(data.ToString().TrimEnd()).Append('"');
        AppendFill(_body, fill);
        AppendStroke(_body, pen);
        _body.Append("/>");
    }

    public void DrawText(ChartText text, Point origin) => DrawTextCore(text, origin, null);

    public void DrawText(ChartText text, Point origin, string attributes) => DrawTextCore(text, origin, attributes);

    public void AddDefinition(string definition) => _defs.Add(definition);

    public void AppendMarkup(string markup) => _postamble.Add(markup);

    private void DrawTextCore(ChartText text, Point origin, string? attributes)
    {
        if (string.IsNullOrEmpty(text.Text))
        {
            return;
        }

        var family = ResolveFontFamily(text);
        if (text.Lines is { } lines)
        {
            foreach (var line in lines)
            {
                if (string.IsNullOrEmpty(line.Text))
                {
                    continue;
                }

                AppendTextElement(_body, text, line.Text, origin.X, origin.Y + line.Top + line.Baseline, family, attributes);
            }

            return;
        }

        AppendTextElement(_body, text, text.Text, origin.X, origin.Y + text.Baseline, family, attributes);
    }

    private static string ResolveFontFamily(ChartText text)
        => string.IsNullOrWhiteSpace(text.FontFamilyName)
            ? FallbackFontStack
            : $"'{text.FontFamilyName.Replace("'", string.Empty, StringComparison.Ordinal)}', {FallbackFontStack}";

    private static void AppendTextElement(
        StringBuilder sb,
        ChartText text,
        string content,
        double x,
        double y,
        string family,
        string? attributes)
    {
        sb.Append("<text x=\"").Append(F(x))
            .Append("\" y=\"").Append(F(y))
            .Append("\" font-family=\"").Append(EscapeAttribute(family))
            .Append("\" font-size=\"").Append(F(text.Size))
            .Append("\" font-weight=\"").Append(text.WeightNumber.ToString(CultureInfo.InvariantCulture))
            .Append('"');
        AppendColor(sb, "fill", text.Color, 1d);
        if (!string.IsNullOrEmpty(attributes))
        {
            sb.Append(' ').Append(attributes);
        }

        sb.Append(" xml:space=\"preserve\">").Append(EscapeText(content)).Append("</text>");
    }

    /// <summary>Wraps the recorded elements into a complete standalone SVG document.</summary>
    public string Build()
    {
        var sb = new StringBuilder();
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"")
            .Append(F(_width))
            .Append("\" height=\"")
            .Append(F(_height))
            .Append("\" viewBox=\"0 0 ")
            .Append(F(_width))
            .Append(' ')
            .Append(F(_height))
            .Append("\" role=\"img\">");
        if (_defs.Count > 0)
        {
            sb.Append("<defs>");
            foreach (var def in _defs)
            {
                sb.Append(def);
            }

            sb.Append("</defs>");
        }

        sb.Append(_body);
        foreach (var markup in _postamble)
        {
            sb.Append(markup);
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    private static void AppendFill(StringBuilder sb, IBrush? brush)
    {
        if (brush is ISolidColorBrush solid)
        {
            AppendColor(sb, "fill", solid.Color, solid.Opacity);
        }
        else
        {
            sb.Append(" fill=\"none\"");
        }
    }

    private static void AppendStroke(StringBuilder sb, IPen? pen)
    {
        if (pen is null || pen.Thickness <= 0d || pen.Brush is not ISolidColorBrush solid)
        {
            sb.Append(" stroke=\"none\"");
            return;
        }

        AppendColor(sb, "stroke", solid.Color, solid.Opacity);
        sb.Append(" stroke-width=\"").Append(F(pen.Thickness)).Append('"');

        if (pen.LineCap == PenLineCap.Round)
        {
            sb.Append(" stroke-linecap=\"round\"");
        }
        else if (pen.LineCap == PenLineCap.Square)
        {
            sb.Append(" stroke-linecap=\"square\"");
        }

        if (pen.LineJoin == PenLineJoin.Round)
        {
            sb.Append(" stroke-linejoin=\"round\"");
        }
        else if (pen.LineJoin == PenLineJoin.Bevel)
        {
            sb.Append(" stroke-linejoin=\"bevel\"");
        }

        if (pen.DashStyle is { Dashes.Count: > 0 } dash)
        {
            sb.Append(" stroke-dasharray=\"");
            for (var i = 0; i < dash.Dashes.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(' ');
                }

                sb.Append(F(dash.Dashes[i]));
            }

            sb.Append('"');
            if (dash.Offset > 0d)
            {
                sb.Append(" stroke-dashoffset=\"").Append(F(dash.Offset)).Append('"');
            }
        }
    }

    private static void AppendColor(StringBuilder sb, string attribute, Color color, double brushOpacity)
    {
        sb.Append(' ').Append(attribute).Append("=\"#")
            .Append(color.R.ToString("X2", CultureInfo.InvariantCulture))
            .Append(color.G.ToString("X2", CultureInfo.InvariantCulture))
            .Append(color.B.ToString("X2", CultureInfo.InvariantCulture))
            .Append('"');
        var alpha = color.A / 255d * brushOpacity;
        if (alpha < 0.999d)
        {
            sb.Append(' ').Append(attribute).Append("-opacity=\"").Append(F(alpha)).Append('"');
        }
    }

    private static string EscapeText(string text)
        => text.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);

    private static string EscapeAttribute(string text)
        => EscapeText(text)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&apos;", StringComparison.Ordinal);

    private static string F(double value)
        => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string F6(double value)
        => value.ToString("0.######", CultureInfo.InvariantCulture);

    private sealed class GroupScope : IDisposable
    {
        private readonly StringBuilder _builder;
        private bool _disposed;

        public GroupScope(StringBuilder builder)
        {
            _builder = builder;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _builder.Append("</g>");
        }
    }
}
