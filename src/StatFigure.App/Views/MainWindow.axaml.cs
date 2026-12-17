using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using StatFigure.App.ViewModels;
using ArcWindow = TKCode.Arc.ArcWindow;

namespace StatFigure.App.Views;

public partial class MainWindow : ArcWindow
{
    private readonly MainWindowViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        Opened += (_, _) => CenterOnWorkArea();
    }

    /// <summary>
    /// Centers the window on the active screen's work area using the real DPI scaling. The built-in CenterScreen
    /// placement can push the window off-screen on scaled displays.
    /// </summary>
    private void CenterOnWorkArea()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            return;
        }

        var scaling = screen.Scaling > 0d ? screen.Scaling : 1d;
        var area = screen.WorkingArea;
        var availableWidth = area.Width / scaling;
        var availableHeight = area.Height / scaling;
        var width = Math.Min(Width, Math.Max(MinWidth, availableWidth - 32d));
        var height = Math.Min(Height, Math.Max(MinHeight, availableHeight - 32d));
        var pixelWidth = (int)Math.Round(width * scaling);
        var pixelHeight = (int)Math.Round(height * scaling);
        var x = area.X + Math.Max(0, (area.Width - pixelWidth) / 2);
        var y = area.Y + Math.Max(0, (area.Height - pixelHeight) / 2);

        Width = width;
        Height = height;
        Position = new Avalonia.PixelPoint(x, y);
    }

    /// <summary>Loads the datasets once the window is open (command-line file arguments).</summary>
    public void LoadInitialFiles(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return;
        }

        Opened += async (_, _) => await _viewModel.LoadFilesAsync(paths);
    }

    private async void OnPickFileClick(object? sender, RoutedEventArgs e)
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
        {
            return;
        }

        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择 SAS XPORT 文件（可多选：ADTTE / ADTR + ADRS）",
                AllowMultiple = true,
                FileTypeFilter =
                [
                    new FilePickerFileType("SAS XPORT 文件") { Patterns = ["*.xpt", "*.XPT"] },
                    FilePickerFileTypes.All,
                ],
            });

            var paths = files
                .Select(file => file.TryGetLocalPath())
                .Where(path => !string.IsNullOrEmpty(path))
                .Select(path => path!)
                .ToList();
            if (paths.Count > 0)
            {
                await _viewModel.LoadFilesAsync(paths);
            }
        }
        catch (Exception)
        {
            // The picker can be dismissed or the platform dialog can fail; the workspace stays as it was.
        }
    }

    private void OnSlotClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: ChartSlotViewModel slot })
        {
            _viewModel.SelectSlot(slot);
        }
    }

    private void OnRemoveConditionClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: CohortConditionItem item })
        {
            _viewModel.Cohort.RemoveCondition(item);
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var hasFiles = e.DataTransfer is { } transfer && transfer.Contains(DataFormat.File);
        e.DragEffects = hasFiles ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        var files = e.DataTransfer?.TryGetFiles()?.ToList();
        if (files is null || files.Count == 0)
        {
            return;
        }

        var paths = files
            .Select(file => file.TryGetLocalPath())
            .Where(path => !string.IsNullOrEmpty(path))
            .Select(path => path!)
            .ToList();
        var xptPaths = paths
            .Where(path => path.EndsWith(".xpt", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var selected = xptPaths.Count > 0 ? xptPaths : paths;
        if (selected.Count > 0)
        {
            _ = _viewModel.LoadFilesAsync(selected);
        }
    }
}
