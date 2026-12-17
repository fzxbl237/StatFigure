using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;

namespace StatFigure.App.ViewModels;

/// <summary>One entry of the sidebar chart catalog: an available chart or a reserved slot for a future chart.</summary>
public sealed partial class ChartSlotViewModel : ObservableObject
{
    public ChartSlotViewModel(ChartSlotDescriptor descriptor)
    {
        Descriptor = descriptor;
        IconGeometry = Geometry.Parse(descriptor.IconData);
        IconBackground = Brush(descriptor.IsAvailable ? descriptor.SoftColor : "#F1F5F9");
        IconForeground = Brush(descriptor.IsAvailable ? descriptor.AccentColor : "#94A3B8");
        _badgeText = descriptor.IsAvailable ? "可用" : "规划中";
        _subtitle = descriptor.Subtitle;
        _badgeBackground = Brush(descriptor.IsAvailable ? "#E6F7F0" : "#F1F5F9");
        _badgeForeground = Brush(descriptor.IsAvailable ? "#0E9F6E" : "#64748B");
    }

    public ChartSlotDescriptor Descriptor { get; }

    public string Id => Descriptor.Id;

    public string Title => Descriptor.Title;

    public string EnglishTitle => Descriptor.EnglishTitle;

    public string Description => Descriptor.Description;

    public string Requirement => Descriptor.Requirement;

    public bool IsAvailable => Descriptor.IsAvailable;

    public Geometry IconGeometry { get; }

    public IBrush IconBackground { get; }

    public IBrush IconForeground { get; }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private string _subtitle;

    [ObservableProperty]
    private string _badgeText;

    [ObservableProperty]
    private IBrush _badgeBackground;

    [ObservableProperty]
    private IBrush _badgeForeground;

    /// <summary>Marks the chart as ready for the loaded dataset (green badge).</summary>
    public void MarkReady(string subtitle)
    {
        Subtitle = subtitle;
        BadgeText = "已就绪";
        BadgeBackground = Brush("#E6F7F0");
        BadgeForeground = Brush("#0E9F6E");
    }

    /// <summary>Restores the catalog default badge and subtitle.</summary>
    public void ResetState()
    {
        Subtitle = Descriptor.Subtitle;
        BadgeText = Descriptor.IsAvailable ? "可用" : "规划中";
        BadgeBackground = Brush(Descriptor.IsAvailable ? "#E6F7F0" : "#F1F5F9");
        BadgeForeground = Brush(Descriptor.IsAvailable ? "#0E9F6E" : "#64748B");
    }

    private static IBrush Brush(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));
}
