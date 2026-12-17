using Avalonia.Media;

namespace StatFigure.App.ViewModels;

/// <summary>View model behind a reserved (planned) chart slot.</summary>
public sealed class PlannedChartViewModel
{
    public PlannedChartViewModel(ChartSlotViewModel slot)
    {
        Slot = slot;
    }

    public ChartSlotViewModel Slot { get; }

    public string Title => Slot.Title;

    public string EnglishTitle => Slot.EnglishTitle;

    public string Description => Slot.Description;

    public string Requirement => Slot.Requirement;

    public Geometry IconGeometry => Slot.IconGeometry;

    public IBrush IconBackground => Slot.IconBackground;

    public IBrush IconForeground => Slot.IconForeground;

    public IReadOnlyList<string> Highlights => Slot.Descriptor.Highlights;
}
