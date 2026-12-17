using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.Km;

namespace StatFigure.Charts;

/// <summary>Vector SVG / HTML / PowerPoint export of the current Kaplan-Meier curves.</summary>
public sealed partial class KmChart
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
        if (data is null || data.Groups.Count == 0)
        {
            DrawEmpty(surface, width, height);
            return;
        }

        var savedPointer = _pointerInside;
        var savedMedianHover = _medianHoverGroup;
        var savedReveal = _revealOverride;

        _pointerInside = false;
        _medianHoverGroup = -1;
        _revealOverride = 1d;
        try
        {
            RenderChart(surface, data, width, height, export: true);
        }
        finally
        {
            _pointerInside = savedPointer;
            _medianHoverGroup = savedMedianHover;
            _revealOverride = savedReveal;
            InvalidateVisual();
        }
    }
}
