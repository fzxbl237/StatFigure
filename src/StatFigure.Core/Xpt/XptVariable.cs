namespace StatFigure.Core.Xpt;

/// <summary>SAS XPORT variable storage type.</summary>
public enum XptVariableType
{
    Numeric = 1,
    Character = 2,
}

/// <summary>Describes one variable (column) of an XPORT member, as stored in its NAMESTR record.</summary>
public sealed class XptVariable
{
    /// <summary>Variable name (up to 8 characters in V5 transport files).</summary>
    public required string Name { get; init; }

    /// <summary>Variable label (up to 40 characters in V5 transport files).</summary>
    public required string Label { get; init; }

    public required XptVariableType Type { get; init; }

    /// <summary>Storage width in bytes (character width, or 8 for numeric).</summary>
    public required int Length { get; init; }

    /// <summary>Byte offset of the variable inside one observation.</summary>
    public required int Position { get; init; }

    /// <summary>SAS display format, for example <c>DATE9.</c> or <c>BEST12.</c>.</summary>
    public string Format { get; init; } = string.Empty;

    /// <summary>SAS informat.</summary>
    public string Informat { get; init; } = string.Empty;

    public bool IsCharacter => Type == XptVariableType.Character;

    public bool IsNumeric => Type == XptVariableType.Numeric;
}
