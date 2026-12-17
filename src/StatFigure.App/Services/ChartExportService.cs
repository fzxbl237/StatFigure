using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using StatFigure.Charts.Rendering;
using TKCode.Arc;
using ArcButton = TKCode.Arc.Button;

namespace StatFigure.App.Services;

/// <summary>Output format of an exported chart.</summary>
public enum ChartExportFormat
{
    /// <summary>Standalone vector SVG document.</summary>
    Svg,

    /// <summary>Self-contained HTML report with the chart embedded as inline SVG.</summary>
    Html,

    /// <summary>Single-slide PowerPoint presentation (.pptx) built from native shapes and text boxes.</summary>
    Pptx,
}

/// <summary>Save-picker and file-writing plumbing shared by the chart views' export commands.</summary>
public static class ChartExportService
{
    /// <summary>Asks the user where to save, then writes the rendered SVG, HTML or PPTX. Returns the saved file name, or null when cancelled.</summary>
    public static async Task<string?> SaveAsync(
        TopLevel? topLevel,
        string baseFileName,
        ChartExportFormat format,
        ChartExportInfo info,
        double width,
        double chartHeight,
        Func<ChartExportInfo, double, double, string> buildSvg,
        Func<ChartExportInfo, double, double, string> buildHtml,
        Func<ChartExportInfo, double, double, byte[]>? buildPptx = null)
    {
        var storage = topLevel?.StorageProvider;
        if (storage is null)
        {
            return null;
        }

        var (extension, title, fileType) = format switch
        {
            ChartExportFormat.Html => ("html", "导出为 HTML 报告", new FilePickerFileType("HTML 报告") { Patterns = ["*.html", "*.htm"] }),
            ChartExportFormat.Pptx => ("pptx", "导出为 PowerPoint 演示文稿", new FilePickerFileType("PowerPoint 演示文稿") { Patterns = ["*.pptx"] }),
            _ => ("svg", "导出为 SVG 矢量图", new FilePickerFileType("SVG 矢量图") { Patterns = ["*.svg"] }),
        };
        var suggested = baseFileName.EndsWith("." + extension, StringComparison.OrdinalIgnoreCase)
            ? baseFileName
            : $"{baseFileName}.{extension}";

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggested,
            DefaultExtension = extension,
            FileTypeChoices = [fileType],
            ShowOverwritePrompt = true,
        });
        if (file is null)
        {
            return null;
        }

        if (format == ChartExportFormat.Pptx)
        {
            if (buildPptx is null)
            {
                throw new InvalidOperationException("当前图表不支持导出为 PowerPoint。");
            }

            var bytes = buildPptx(info, width, chartHeight);
            var pptxPath = file.TryGetLocalPath();
            if (!string.IsNullOrEmpty(pptxPath))
            {
                if (!Path.HasExtension(pptxPath))
                {
                    pptxPath += "." + extension;
                }

                await File.WriteAllBytesAsync(pptxPath, bytes);
                return Path.GetFileName(pptxPath);
            }

            await using var pptxStream = await file.OpenWriteAsync();
            pptxStream.SetLength(0);
            await pptxStream.WriteAsync(bytes);
            await pptxStream.FlushAsync();
            return file.Name;
        }

        var content = format == ChartExportFormat.Html ? buildHtml(info, width, chartHeight) : buildSvg(info, width, chartHeight);
        var path = file.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path))
        {
            if (!Path.HasExtension(path))
            {
                path += "." + extension;
            }

            await File.WriteAllTextAsync(path, content, new UTF8Encoding(false));
            return Path.GetFileName(path);
        }

        await using var stream = await file.OpenWriteAsync();
        stream.SetLength(0);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        await writer.WriteAsync(content);
        return file.Name;
    }

    /// <summary>Removes characters that are invalid in file names.</summary>
    public static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            builder.Append(invalid.Contains(ch) ? '_' : ch);
        }

        return builder.ToString();
    }

    /// <summary>Small modal message dialog used when an export fails.</summary>
    public static async Task ShowMessageAsync(Window? owner, string title, string message)
    {
        if (owner is null)
        {
            return;
        }

        var dialog = new ArcWindow
        {
            Title = title,
            Width = 440,
            MinHeight = 0,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            TitleBar = new TitleBar
            {
                ShowMinimizeButton = false,
                ShowMaximizeButton = false,
            },
            Content = new StackPanel
            {
                Margin = new Thickness(24, 20, 24, 18),
                Spacing = 18,
                Children =
                {
                    new TextBlock
                    {
                        Text = message,
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 21,
                        FontSize = 13,
                    },
                    new ArcButton
                    {
                        Content = "确定",
                        Variant = ButtonVariant.Primary,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        MinWidth = 84,
                    },
                },
            },
        };

        if (dialog.Content is StackPanel panel && panel.Children[^1] is ArcButton ok)
        {
            ok.Click += (_, _) => dialog.Close();
        }

        await dialog.ShowDialog(owner);
    }
}
