using System.Globalization;

namespace StatFigure.Core.Xpt;

/// <summary>
/// Converts SAS XPORT numerics: 8-byte IBM System/360 hexadecimal floating point values, including the
/// missing-value encodings ('.', '_' and special missings .A-.Z).
/// </summary>
public static class IbmFloat
{
    /// <summary>Decodes one big-endian 8-byte IBM double. Returns <see langword="null"/> for SAS missing values.</summary>
    public static double? Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 8)
        {
            return null;
        }

        var first = bytes[0];
        var restZero = true;
        for (var i = 1; i < 8; i++)
        {
            if (bytes[i] != 0)
            {
                restZero = false;
                break;
            }
        }

        // Missing values: first byte is '.', 'A'-'Z' or '_' and the remaining seven bytes are zero.
        if (restZero && (first == 0x2E || first == 0x5F || (first >= 0x41 && first <= 0x5A)))
        {
            return null;
        }

        if (restZero && (first & 0x7F) == 0)
        {
            return 0d;
        }

        var negative = (first & 0x80) != 0;
        var exponent = (first & 0x7F) - 64;

        ulong mantissa = 0;
        for (var i = 1; i < 8; i++)
        {
            mantissa = (mantissa << 8) | bytes[i];
        }

        if (mantissa == 0)
        {
            return negative ? -0d : 0d;
        }

        // value = (-1)^s * (mantissa / 2^56) * 16^exponent = mantissa * 2^(4*exponent - 56)
        var value = Math.ScaleB((double)mantissa, 4 * exponent - 56);
        return negative ? -value : value;
    }
}

/// <summary>Formats stored XPT values for display, including SAS date, datetime and time formats.</summary>
public static class XptValueFormatter
{
    private static readonly DateTime s_sasEpoch = new(1960, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>True when the variable's SAS format describes a date, time or datetime value.</summary>
    public static bool IsTemporalFormat(string? format)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return false;
        }

        var name = NormalizeFormat(format);
        return name.StartsWith("DATE", StringComparison.Ordinal)
            || name.StartsWith("DATETIME", StringComparison.Ordinal)
            || name.StartsWith("YYMMDD", StringComparison.Ordinal)
            || name.StartsWith("MMDDYY", StringComparison.Ordinal)
            || name.StartsWith("DDMMYY", StringComparison.Ordinal)
            || name.StartsWith("TIME", StringComparison.Ordinal)
            || name.StartsWith("E8601", StringComparison.Ordinal)
            || name.StartsWith("B8601", StringComparison.Ordinal)
            || name.StartsWith("IS8601", StringComparison.Ordinal);
    }

    /// <summary>
    /// Formats a stored numeric value. Temporal formats become ISO-like text, other numbers keep a compact
    /// representation without trailing zeros.
    /// </summary>
    public static string? FormatNumeric(double? value, string? format)
    {
        if (value is null || double.IsNaN(value.Value))
        {
            return null;
        }

        var raw = value.Value;
        if (IsTemporalFormat(format))
        {
            var name = NormalizeFormat(format!);
            if (name.StartsWith("TIME", StringComparison.Ordinal) && !name.StartsWith("DATETIME", StringComparison.Ordinal))
            {
                return FormatTime(raw);
            }

            if (name.StartsWith("DATETIME", StringComparison.Ordinal)
                || name.StartsWith("E8601DT", StringComparison.Ordinal)
                || name.StartsWith("B8601DT", StringComparison.Ordinal)
                || name.StartsWith("IS8601DT", StringComparison.Ordinal))
            {
                return FormatDateTime(raw);
            }

            return FormatDate(raw);
        }

        return FormatNumber(raw);
    }

    /// <summary>Converts a SAS date (days since 1960-01-01) to a date.</summary>
    public static DateTime? ToDate(double days)
    {
        if (double.IsNaN(days) || double.IsInfinity(days) || days < -200000 || days > 200000)
        {
            return null;
        }

        return s_sasEpoch.AddDays(Math.Floor(days));
    }

    /// <summary>Formats a number without trailing zeros (for example 37.026694 → "37.026694", 3 → "3").</summary>
    public static string FormatNumber(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return string.Empty;
        }

        if (value == Math.Floor(value) && Math.Abs(value) < 1e15)
        {
            return ((long)value).ToString(CultureInfo.InvariantCulture);
        }

        return value.ToString("G12", CultureInfo.InvariantCulture);
    }

    private static string NormalizeFormat(string format)
    {
        var trimmed = format.Trim();
        if (trimmed.StartsWith('$'))
        {
            trimmed = trimmed[1..];
        }

        var dot = trimmed.IndexOf('.');
        if (dot >= 0)
        {
            trimmed = trimmed[..dot];
        }

        var digits = trimmed.Length;
        while (digits > 0 && char.IsDigit(trimmed[digits - 1]))
        {
            digits--;
        }

        return trimmed[..digits].ToUpperInvariant();
    }

    private static string? FormatDate(double days)
    {
        var date = ToDate(days);
        return date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string? FormatDateTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < -2e10 || seconds > 2e10)
        {
            return null;
        }

        var stamp = s_sasEpoch.AddSeconds(seconds);
        return stamp.TimeOfDay == TimeSpan.Zero
            ? stamp.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : stamp.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    private static string FormatTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds))
        {
            return string.Empty;
        }

        var span = TimeSpan.FromSeconds(Math.Abs(seconds));
        return $"{(seconds < 0 ? "-" : string.Empty)}{(int)span.TotalHours:00}:{span.Minutes:00}:{span.Seconds:00}";
    }
}
