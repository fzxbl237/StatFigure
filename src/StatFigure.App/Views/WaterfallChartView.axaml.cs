using Avalonia.Controls;
using Avalonia.Interactivity;
using StatFigure.App.Services;
using StatFigure.App.ViewModels;

namespace StatFigure.App.Views;

public partial class WaterfallChartView : UserControl
{
    public WaterfallChartView()
    {
        InitializeComponent();
    }

    private async void OnExportSvgClick(object? sender, RoutedEventArgs e)
        => await ExportAsync(ChartExportFormat.Svg);

    private async void OnExportHtmlClick(object? sender, RoutedEventArgs e)
        => await ExportAsync(ChartExportFormat.Html);

    private async void OnExportPptxClick(object? sender, RoutedEventArgs e)
        => await ExportAsync(ChartExportFormat.Pptx);

    private async Task ExportAsync(ChartExportFormat format)
    {
        if (DataContext is not WaterfallChartViewModel vm || !vm.IsSupported || vm.PlotData is null)
        {
            return;
        }

        try
        {
            var info = vm.BuildExportInfo();
            await ChartExportService.SaveAsync(
                TopLevel.GetTopLevel(this),
                ChartExportService.SanitizeFileName(vm.ExportBaseFileName),
                format,
                info,
                vm.ExportWidth,
                vm.ExportChartHeight,
                Chart.ExportSvg,
                Chart.ExportHtml,
                Chart.ExportPptx);
        }
        catch (Exception ex)
        {
            await ChartExportService.ShowMessageAsync(TopLevel.GetTopLevel(this) as Window, "导出失败", $"无法导出图表：{ex.Message}");
        }
    }
}
