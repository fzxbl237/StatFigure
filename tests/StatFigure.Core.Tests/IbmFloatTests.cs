using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Core.Tests;

public class IbmFloatTests
{
    [Fact]
    public void Decode_Zero_IsZero()
    {
        Assert.Equal(0d, IbmFloat.Decode(new byte[8]));
    }

    [Fact]
    public void Decode_MissingValues_ReturnNull()
    {
        Assert.Null(IbmFloat.Decode([0x2E, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Null(IbmFloat.Decode([0x41, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Null(IbmFloat.Decode([0x5A, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Null(IbmFloat.Decode([0x5F, 0, 0, 0, 0, 0, 0, 0]));
    }

    [Theory]
    [InlineData(new byte[] { 0x41, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, 1.0)]
    [InlineData(new byte[] { 0xC1, 0x28, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, -2.5)]
    [InlineData(new byte[] { 0x42, 0x64, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, 100.0)]
    [InlineData(new byte[] { 0x40, 0x80, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, 0.5)]
    public void Decode_KnownEncodings(byte[] bytes, double expected)
    {
        Assert.Equal(expected, IbmFloat.Decode(bytes)!.Value, 12);
    }

    [Fact]
    public void FormatNumeric_TemporalFormats_BecomeIsoText()
    {
        // 2023-04-28 is 23128 days after 1960-01-01.
        Assert.Equal("2023-04-28", XptValueFormatter.FormatNumeric(23128, "DATE9."));
        Assert.Equal("37.026694", XptValueFormatter.FormatNumeric(37.026694, "BEST12."));
        Assert.Equal("3", XptValueFormatter.FormatNumeric(3, "BEST12."));
        Assert.Null(XptValueFormatter.FormatNumeric(null, "DATE9."));
    }
}
