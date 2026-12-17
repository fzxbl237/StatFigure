using Avalonia;
using Avalonia.Controls.Documents;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Box;

namespace StatFigure.Charts;

/// <summary>Static SVG/HTML export for <see cref="BoxChart"/>; hover overlays are omitted.</summary>
public sealed partial class BoxChart
{
    /// <summary>Paints the chart into a standalone SVG document.</summary>
    public string ExportSvg(ChartExportInfo info, double width, double chartHeight)
        => ChartExporter.BuildSvg(TextElement.GetFontFamily(this), info, width, chartHeight, DrawExportChart);

    /// <summary>Paints the chart into a self-contained HTML report with the chart as inline SVG.</summary>
    public string ExportHtml(ChartExportInfo info, double width, double chartHeight)
        => ChartExporter.BuildHtml(TextElement.GetFontFamily(this), info, width, chartHeight, DrawExportChart);

    /// <summary>Renders the current chart into a single-slide PowerPoint presentation (.pptx).</summary>
    public byte[] ExportPptx(ChartExportInfo info, double width, double chartHeight)
        => ChartExporter.BuildPptx(TextElement.GetFontFamily(this), info, width, chartHeight, DrawExportChart);

    private void DrawExportChart(IChartSurface surface, double width, double height)
    {
        var data = Data;
        if (data is null || data.Groups.Count == 0)
        {
            DrawEmpty(surface, width, height);
            return;
        }

        var savedPointerInside = _pointerInside;
        var savedHoverGroup = _hoverGroup;
        var savedRevealOverride = _revealOverride;
        _pointerInside = false;
        _hoverGroup = -1;
        _revealOverride = 1d;
        try
        {
            RenderChart(surface, data, width, height, export: true);
        }
        finally
        {
            _pointerInside = savedPointerInside;
            _hoverGroup = savedHoverGroup;
            _revealOverride = savedRevealOverride;
            InvalidateVisual();
            _tooltip.InvalidateVisual();
        }
    }
}
