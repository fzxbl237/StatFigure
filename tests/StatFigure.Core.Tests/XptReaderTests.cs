using StatFigure.Core.Adam;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Core.Tests;

public class XptReaderTests
{
    private static string Asset(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", name);

    [Fact]
    public void Read_Adtte_ReadsMetadataAndShape()
    {
        var table = XptReader.Read(Asset("adtte.xpt"));

        Assert.Equal("ADTTE", table.Name);
        Assert.Equal("Data for the Time to Event Analyses", table.Label);
        Assert.Equal("SASLIB", table.Library);
        Assert.Equal(30, table.Variables.Count);
        Assert.Equal(30, table.Columns.Count);
        Assert.Equal(23, table.RowCount);

        var aval = table.FindColumn("AVAL")!;
        Assert.True(aval.Variable.IsNumeric);
        Assert.Equal("Analysis Value", aval.Variable.Label);

        var paramcd = table.FindColumn("PARAMCD")!;
        Assert.True(paramcd.IsCharacter);
        Assert.Equal("Parameter Code", paramcd.Variable.Label);

        var adt = table.FindColumn("ADT")!;
        Assert.Equal("DATE9.", adt.Variable.Format);
    }

    [Fact]
    public void Read_Adtte_ReadsValuesIncludingMissing()
    {
        var table = XptReader.Read(Asset("adtte.xpt"));

        Assert.Equal("RGT-419B-102-01001", table.FindColumn("USUBJID")!.GetString(0));
        Assert.Equal("PFS", table.FindColumn("PARAMCD")!.GetString(0));
        Assert.Equal(36.271047, table.FindColumn("AVAL")!.GetNumber(0)!.Value, 6);
        Assert.Equal(0d, table.FindColumn("CNSR")!.GetNumber(0)!.Value);
        Assert.Equal("2026-05-05", table.FindColumn("ADT")!.GetDisplay(0));
        Assert.Equal("2023-04-28", table.FindColumn("TRTSDT")!.GetDisplay(0));

        // DTHDT is missing for subject 01001 (no death).
        Assert.Null(table.FindColumn("DTHDT")!.GetNumber(0));
        Assert.Null(table.FindColumn("DTHDT")!.GetDisplay(0));

        // Subject 01002 died on 2023-10-11.
        var osRow = Enumerable.Range(0, table.RowCount).First(r =>
            table.FindColumn("PARAMCD")!.GetString(r) == "OS" &&
            table.FindColumn("USUBJID")!.GetString(r) == "RGT-419B-102-01002");
        Assert.Equal(5.059548, table.FindColumn("AVAL")!.GetNumber(osRow)!.Value, 6);
        Assert.Equal("2023-10-11", table.FindColumn("DTHDT")!.GetDisplay(osRow));
        Assert.Equal("Death", table.FindColumn("EVNTDESC")!.GetString(osRow));
    }

    [Fact]
    public void Read_Adsl_ReadsWideDataset()
    {
        var table = XptReader.Read(Asset("adsl.xpt"));

        Assert.Equal("ADSL", table.Name);
        Assert.Equal(102, table.Variables.Count);
        Assert.Equal(15, table.RowCount);
        Assert.Equal(AdamDatasetKind.Adsl, AdamDatasetDetector.Detect(table));
        Assert.NotNull(table.FindColumn("USUBJID")!.GetString(0));
    }

    [Fact]
    public void Read_NonXptBytes_Throws()
    {
        var bytes = new byte[400];
        Assert.Throws<XptFormatException>(() => XptReader.Read(bytes));
    }

    [Fact]
    public void ReadAll_ReturnsSingleMemberForSingleMemberFile()
    {
        var tables = XptReader.ReadAll(File.ReadAllBytes(Asset("adtte.xpt")));
        Assert.Single(tables);
    }
}
