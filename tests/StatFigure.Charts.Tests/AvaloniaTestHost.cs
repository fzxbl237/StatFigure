using Avalonia;
using Avalonia.Headless;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace StatFigure.Charts.Tests;

/// <summary>Minimal Avalonia application used to boot the headless test platform.</summary>
internal sealed class TestApp : Application
{
}

/// <summary>
/// Boots Avalonia once per test process on the headless platform with Skia so text shaping/measurement
/// behaves exactly as in the desktop app when charts render their SVG/HTML exports.
/// </summary>
internal static class AvaloniaTestHost
{
    private static readonly object Gate = new();
    private static bool s_initialized;

    public static void EnsureInitialized()
    {
        lock (Gate)
        {
            if (s_initialized)
            {
                return;
            }

            AppBuilder.Configure<TestApp>()
                .UseSkia()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                .SetupWithoutStarting();
            s_initialized = true;
        }
    }
}
