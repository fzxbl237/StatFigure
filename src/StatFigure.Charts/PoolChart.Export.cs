using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.PoolPlot;

namespace StatFigure.Charts;

/// <summary>Vector SVG / HTML / PowerPoint export of the current pool plot data.</summary>
public sealed partial class PoolChart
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
        _exportMarkerHits.Clear();
        if (data is null || data.Subjects.Count == 0)
        {
            DrawEmpty(surface, width, height);
            return;
        }

        var savedPointer = _pointerInside;
        var savedHover = _hoverIndex;
        var savedMarker = _hoverMarker;
        var savedMarkerSubject = _hoverMarkerSubject;
        var savedReveal = _revealOverride;

        _pointerInside = false;
        _hoverIndex = -1;
        _hoverMarker = null;
        _hoverMarkerSubject = -1;
        _revealOverride = 1d;
        try
        {
            var interactive = surface as IInteractiveSurface;
            RenderChart(surface, data, width, height, export: true, interactive);
            if (interactive is not null)
            {
                DrawInteractiveOverlay(surface, interactive, data, width, height);
            }
        }
        finally
        {
            _pointerInside = savedPointer;
            _hoverIndex = savedHover;
            _hoverMarker = savedMarker;
            _hoverMarkerSubject = savedMarkerSubject;
            _revealOverride = savedReveal;
            InvalidateVisual();
        }
    }
}
