using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using StatFigure.App.Views;

namespace StatFigure.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;

            // Optional: StatFigure.exe <file.xpt> [<file2.xpt> ...] opens datasets on start (demos and smoke checks).
            var initial = desktop.Args?
                .Where(a => !a.StartsWith('-') && File.Exists(a))
                .ToList();
            if (initial is { Count: > 0 })
            {
                window.LoadInitialFiles(initial);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
