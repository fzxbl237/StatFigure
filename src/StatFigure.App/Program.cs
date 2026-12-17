using Avalonia;
using Avalonia.Media;
using TKCode.Arc;

namespace StatFigure.App;

internal static class Program
{
    // Avalonia is not ready until Main runs: do not use any Avalonia API before BuildAvaloniaApp().
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Also used by the XAML previewer of your IDE.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                DefaultFamilyName = "Inter",
                FontFallbacks =
                [
                    new FontFallback
                    {
                        UnicodeRange = new UnicodeRange(0x2E80, 0x9FFF),
                        FontFamily = new FontFamily("Microsoft YaHei UI"),
                    },
                    new FontFallback
                    {
                        UnicodeRange = new UnicodeRange(0x3000, 0x303F),
                        FontFamily = new FontFamily("Microsoft YaHei UI"),
                    },
                    new FontFallback
                    {
                        UnicodeRange = new UnicodeRange(0xFF00, 0xFFEF),
                        FontFamily = new FontFamily("Microsoft YaHei UI"),
                    },
                ],
            })
            .UseArc(arc => arc
                .UseArcControls()
                .WithTheme(t => t
                    .Appearance(ArcAppearance.Light)
                    .Accent(Color.Parse("#2563EB"))))
            .LogToTrace();
}
