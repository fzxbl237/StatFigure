using System.Globalization;
using Avalonia.Data.Converters;

namespace StatFigure.App.Converters;

/// <summary>Shows the state text of a boolean toggle, e.g. ConverterParameter "显示|隐藏".</summary>
public sealed class ToggleTextConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var parts = (parameter as string ?? string.Empty).Split('|');
        var text = parts.Length > 0 ? parts[0] : string.Empty;
        return value is true || parts.Length < 2 ? text : parts[1];
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
