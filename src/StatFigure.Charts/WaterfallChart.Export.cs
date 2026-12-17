using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Waterfall;

namespace StatFigure.Charts;

/// <summary>Vector SVG / HTML / PowerPoint export of the current waterfall plot.</summary>
public sealed partial class WaterfallChart
{
    /// <summary>Renders the current chart into a standalone SVG document.</summary>
    public string ExportSvg(ChartExportInfo info, double width, double chartHeight)
        => ChartExporter.BuildSvg(TextElement.GetFontFamily(this), info, width, chartHeight, DrawExportChart);

    /// <summary>Renders the current chart into a self-contained HTML report.</summary>
    public string ExportHtml(ChartExportInfo info, double width, double chartHeight)
        => ChartExporter.BuildHtml(TextElement.GetFontFamily(this), info, width, chartHeight, DrawExportChart);

    /// <summary>Renders the current chart into a single-slide PowerPoint presentation (.pptx).</summary>
    public byte[] ExportPptx(ChartExportInfo info, double width, double chartHeight)
        => ChartExporter.BuildPptx(TextElement.GetFontFamily(this), info, width, chartHeight, DrawExportChart);

    private void DrawExportChart(IChartSurface surface, double width, double height)
    {
        var data = Data;
        if (data is null || data.Subjects.Count == 0)
        {
            DrawEmpty(surface, width, height);
            return;
        }

        var savedPointer = _pointer;
        var savedPointerInside = _pointerInside;
        var savedHover = _hoverIndex;
        var savedReveal = _revealOverride;

        _pointerInside = false;
        _hoverIndex = -1;
        _revealOverride = 1d;
        try
        {
            RenderChart(surface, data, width, height, export: true);
        }
        finally
        {
            _pointer = savedPointer;
            _pointerInside = savedPointerInside;
            _hoverIndex = savedHover;
            _revealOverride = savedReveal;
            InvalidateVisual();
        }
    }
}
