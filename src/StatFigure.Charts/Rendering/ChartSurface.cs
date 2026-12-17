using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;

namespace StatFigure.Charts.Rendering;

/// <summary>One laid-out line of a wrapped <see cref="ChartText"/>.</summary>
public sealed record ChartTextLine(string Text, double Top, double Width, double Height, double Baseline);

/// <summary>Measured text run shared by the on-screen renderer and the export backends.</summary>
public sealed class ChartText
{
    internal ChartText(
        FormattedText formatted,
        string text,
        double size,
        FontWeight weight,
        Color color,
        string fontFamily,
        IReadOnlyList<ChartTextLine>? lines = null)
    {
        Formatted = formatted;
        Text = text;
        Size = size;
        Weight = weight;
        Color = color;
        FontFamilyName = fontFamily;
        Lines = lines;
        Width = formatted.Width;
        Height = formatted.Height;
        Baseline = formatted.Baseline;
    }

    public string Text { get; }

    /// <summary>Laid-out lines when the text was created with wrapping; <see langword="null"/> for plain single-line runs.</summary>
    public IReadOnlyList<ChartTextLine>? Lines { get; }

    public double Size { get; }

    public FontWeight Weight { get; }

    public Color Color { get; }

    public string FontFamilyName { get; }

    public double Width { get; }

    public double Height { get; }

    /// <summary>Distance from the top of the text box to the baseline (used by the SVG backend).</summary>
    public double Baseline { get; }

    internal FormattedText Formatted { get; }

    /// <summary>CSS/SVG numeric font weight of this run.</summary>
    public int WeightNumber => Weight == FontWeight.Bold
        ? 700
        : Weight == FontWeight.SemiBold
            ? 600
            : Weight == FontWeight.Medium
                ? 500
                : Weight == FontWeight.Light
                    ? 300
                    : 400;
}

/// <summary>Creates measured <see cref="ChartText"/> runs with Avalonia's text engine.</summary>
public static class ChartTextFactory
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("zh-CN");

    public static ChartText Create(FontFamily family, string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal)
    {
        var color = (brush as ISolidColorBrush)?.Color ?? Colors.Black;
        // "$Default" is Avalonia's placeholder family; resolve it to the app's primary font for consistent metrics.
        var familyName = family.Name;
        var effectiveFamily = family;
        if (string.IsNullOrWhiteSpace(familyName) || familyName.StartsWith('$'))
        {
            familyName = "Inter";
            effectiveFamily = new FontFamily(familyName);
        }

        var formatted = new FormattedText(
            text,
            Culture,
            FlowDirection.LeftToRight,
            new Typeface(effectiveFamily, FontStyle.Normal, weight),
            size,
            brush);
        return new ChartText(formatted, text, size, weight, color, familyName);
    }

    public static ChartText Create(FontFamily family, string text, double size, Color color, FontWeight weight = FontWeight.Normal)
        => Create(family, text, size, new ImmutableSolidColorBrush(color), weight);

    /// <summary>Creates a wrapped text run (ellipsis after <paramref name="maxLines"/> lines) whose laid-out lines are also recorded for SVG emission.</summary>
    public static ChartText CreateBlock(
        FontFamily family,
        string text,
        double size,
        IBrush brush,
        double maxWidth,
        int maxLines,
        TextTrimming trimming,
        FontWeight weight = FontWeight.Normal)
    {
        var color = (brush as ISolidColorBrush)?.Color ?? Colors.Black;
        var familyName = family.Name;
        var effectiveFamily = family;
        if (string.IsNullOrWhiteSpace(familyName) || familyName.StartsWith('$'))
        {
            familyName = "Inter";
            effectiveFamily = new FontFamily(familyName);
        }

        var typeface = new Typeface(effectiveFamily, FontStyle.Normal, weight);
        var formatted = new FormattedText(text, Culture, FlowDirection.LeftToRight, typeface, size, brush)
        {
            MaxTextWidth = maxWidth,
            MaxLineCount = maxLines,
            Trimming = trimming,
        };

        var layout = new TextLayout(
            text,
            typeface,
            size,
            brush,
            TextAlignment.Left,
            TextWrapping.Wrap,
            trimming,
            textDecorations: null,
            FlowDirection.LeftToRight,
            maxWidth: maxWidth,
            maxHeight: double.PositiveInfinity,
            lineHeight: double.NaN,
            letterSpacing: 0d,
            maxLines: maxLines);

        var lines = new List<ChartTextLine>(layout.TextLines.Count);
        var top = 0d;
        foreach (var line in layout.TextLines)
        {
            var lineText = new StringBuilder();
            foreach (var run in line.TextRuns)
            {
                switch (run)
                {
                    case ShapedTextRun shaped:
                        lineText.Append(shaped.Text);
                        break;
                    case TextCharacters characters:
                        lineText.Append(characters.Text);
                        break;
                }
            }

            lines.Add(new ChartTextLine(lineText.ToString(), top, line.Width, line.Height, line.Baseline));
            top += line.Height;
        }

        return new ChartText(formatted, text, size, weight, color, familyName, lines);
    }
}

/// <summary>One command of a <see cref="ChartPath"/>.</summary>
public enum ChartPathCommandKind
{
    MoveTo,
    LineTo,
    Close,
}

public readonly record struct ChartPathCommand(ChartPathCommandKind Kind, Point Point, bool Filled);

/// <summary>Backend-neutral vector path; converted to a StreamGeometry for Avalonia or a path data string for SVG.</summary>
public sealed class ChartPath
{
    private readonly List<ChartPathCommand> _commands = [];

    public IReadOnlyList<ChartPathCommand> Commands => _commands;

    public ChartPath MoveTo(Point point, bool filled = true)
    {
        _commands.Add(new ChartPathCommand(ChartPathCommandKind.MoveTo, point, filled));
        return this;
    }

    public ChartPath LineTo(Point point)
    {
        _commands.Add(new ChartPathCommand(ChartPathCommandKind.LineTo, point, false));
        return this;
    }

    public ChartPath Close()
    {
        _commands.Add(new ChartPathCommand(ChartPathCommandKind.Close, default, false));
        return this;
    }

    /// <summary>Builds an Avalonia geometry equivalent to this path.</summary>
    public StreamGeometry ToGeometry()
    {
        var geometry = new StreamGeometry();
        using var stream = geometry.Open();
        var figureOpen = false;
        foreach (var command in _commands)
        {
            switch (command.Kind)
            {
                case ChartPathCommandKind.MoveTo:
                    if (figureOpen)
                    {
                        stream.EndFigure(false);
                    }

                    stream.BeginFigure(command.Point, command.Filled);
                    figureOpen = true;
                    break;

                case ChartPathCommandKind.LineTo:
                    if (!figureOpen)
                    {
                        stream.BeginFigure(command.Point, true);
                        figureOpen = true;
                    }
                    else
                    {
                        stream.LineTo(command.Point);
                    }

                    break;

                case ChartPathCommandKind.Close:
                    if (figureOpen)
                    {
                        stream.EndFigure(true);
                        figureOpen = false;
                    }

                    break;
            }
        }

        if (figureOpen)
        {
            stream.EndFigure(false);
        }

        return geometry;
    }
}

/// <summary>Drawing backend used by the chart controls: Avalonia on screen, SVG for export.</summary>
public interface IChartSurface
{
    IDisposable PushOpacity(double opacity);

    IDisposable PushClip(Rect rect);

    IDisposable PushTransform(Matrix matrix);

    void DrawLine(IPen pen, Point start, Point end);

    void DrawRectangle(IBrush? fill, IPen? pen, RoundedRect rect, BoxShadows shadows = default);

    void DrawEllipse(IBrush? fill, IPen? pen, Point center, double radiusX, double radiusY);

    void DrawPath(ChartPath path, IBrush? fill, IPen? pen);

    void DrawText(ChartText text, Point origin);
}

/// <summary>Extra capabilities exposed by export surfaces that can embed interactive hover layers (the SVG backend).</summary>
public interface IInteractiveSurface
{
    /// <summary>Opens a group carrying extra raw attributes, for example <c>class</c> / <c>data-*</c> hooks.</summary>
    IDisposable PushAttributeGroup(string attributes);

    /// <summary>Draws text with extra raw attributes appended to the emitted element.</summary>
    void DrawText(ChartText text, Point origin, string attributes);

    /// <summary>Adds a raw definition (such as an SVG filter) to the document defs.</summary>
    void AddDefinition(string definition);

    /// <summary>Appends raw markup (such as an embedded script) after the recorded chart body.</summary>
    void AppendMarkup(string markup);
}

/// <summary>On-screen backend that forwards every call to an Avalonia <see cref="DrawingContext"/>.</summary>
public sealed class AvaloniaChartSurface : IChartSurface
{
    private readonly DrawingContext _context;

    public AvaloniaChartSurface(DrawingContext context)
    {
        _context = context;
    }

    public IDisposable PushOpacity(double opacity) => _context.PushOpacity(opacity);

    public IDisposable PushClip(Rect rect) => _context.PushClip(rect);

    public IDisposable PushTransform(Matrix matrix) => _context.PushTransform(matrix);

    public void DrawLine(IPen pen, Point start, Point end) => _context.DrawLine(pen, start, end);

    public void DrawRectangle(IBrush? fill, IPen? pen, RoundedRect rect, BoxShadows shadows = default)
    {
        if (shadows.Count > 0)
        {
            _context.DrawRectangle(fill, pen, rect, shadows);
        }
        else
        {
            _context.DrawRectangle(fill, pen, rect);
        }
    }

    public void DrawEllipse(IBrush? fill, IPen? pen, Point center, double radiusX, double radiusY)
        => _context.DrawEllipse(fill, pen, center, radiusX, radiusY);

    public void DrawPath(ChartPath path, IBrush? fill, IPen? pen) => _context.DrawGeometry(fill, pen, path.ToGeometry());

    public void DrawText(ChartText text, Point origin) => _context.DrawText(text.Formatted, origin);
}
