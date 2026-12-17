namespace StatFigure.Core.Xpt;

/// <summary>Thrown when a file is not a readable SAS XPORT transport file.</summary>
public sealed class XptFormatException : Exception
{
    public XptFormatException(string message)
        : base(message)
    {
    }

    public XptFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
