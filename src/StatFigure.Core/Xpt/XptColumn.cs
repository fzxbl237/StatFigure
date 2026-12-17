namespace StatFigure.Core.Xpt;

/// <summary>One parsed column: either character or numeric, stored in a compact typed array.</summary>
public sealed class XptColumn
{
    private readonly string?[]? _text;
    private readonly double?[]? _numbers;

    internal XptColumn(XptVariable variable, string?[] text)
    {
        Variable = variable;
        _text = text;
    }

    internal XptColumn(XptVariable variable, double?[] numbers)
    {
        Variable = variable;
        _numbers = numbers;
    }

    public XptVariable Variable { get; }

    public int Count => _text?.Length ?? _numbers?.Length ?? 0;

    public bool IsCharacter => _text is not null;

    public bool IsNumeric => _numbers is not null;

    /// <summary>Character value at <paramref name="row"/>; blank values are returned as <see langword="null"/>.</summary>
    public string? GetString(int row) => _text is null ? null : _text[row];

    /// <summary>Numeric value at <paramref name="row"/>; SAS missing values are returned as <see langword="null"/>.</summary>
    public double? GetNumber(int row) => _numbers is null ? null : _numbers[row];

    /// <summary>Text form of the value at <paramref name="row"/>, honoring SAS date/time formats.</summary>
    public string? GetDisplay(int row)
    {
        if (_text is not null)
        {
            return _text[row];
        }

        return _numbers is null ? null : XptValueFormatter.FormatNumeric(_numbers[row], Variable.Format);
    }

    /// <summary>Creates a column holding only the values at <paramref name="rows"/> (in that order).</summary>
    internal XptColumn SelectRows(IReadOnlyList<int> rows)
    {
        if (_text is not null)
        {
            var text = new string?[rows.Count];
            for (var i = 0; i < rows.Count; i++)
            {
                text[i] = _text[rows[i]];
            }

            return new XptColumn(Variable, text);
        }

        var numbers = new double?[rows.Count];
        if (_numbers is not null)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                numbers[i] = _numbers[rows[i]];
            }
        }

        return new XptColumn(Variable, numbers);
    }
}
