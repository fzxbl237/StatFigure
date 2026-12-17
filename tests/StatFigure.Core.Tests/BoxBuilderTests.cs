using StatFigure.Core.Charts.Box;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Core.Tests;

public class BoxBuilderTests
{
    private static XptTable Adtte() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtte.xpt"));

    private static XptTable Adtr() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtr.xpt"));

    private static XptTable Adsl() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adsl.xpt"));

    private static void AssertClose(double expected, double actual, double tolerance = 1e-6)
        => Assert.InRange(Math.Abs(expected - actual), 0d, tolerance);

    [Fact]
    public void CanBuild_AndListParameters_RecognizeBdsStyleDatasets()
    {
        Assert.True(BoxBuilder.CanBuild(Adtte()));
        Assert.True(BoxBuilder.CanBuild(Adtr()));
        Assert.False(BoxBuilder.CanBuild(Adsl()));

        var tteOptions = BoxBuilder.ListParameters(Adtte());
        Assert.Equal(["PFS", "DOR", "OS"], tteOptions.Select(o => o.Code));
        Assert.Equal([11, 1, 11], tteOptions.Select(o => o.Count));

        var trOptions = BoxBuilder.ListParameters(Adtr());
        Assert.Contains(trOptions, o => o.Code == "SUMDIAM" && o.Name == "Sum of Diameter (mm)" && o.Count == 12);
        Assert.Empty(BoxBuilder.ListParameters(Adsl()));
    }

    [Fact]
    public void Build_AdtteOs_ComputesQuartilesAndWhiskersPerGroup()
    {
        var result = BoxBuilder.Build(Adtte(), new BoxPlotRequest("OS"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("ADTTE", data.DatasetName);
        Assert.Equal("OS", data.ParameterCode);
        Assert.Equal("Overall Survival (months)", data.ParameterName);
        Assert.Equal("months", data.ValueUnit);
        Assert.Equal("TRTP", data.GroupVariable);
        Assert.Equal(["150 mg QD", "150 mg BID", "200 mg BID"], data.Groups.Select(g => g.Group));
        Assert.Equal([0, 1, 2], data.Groups.Select(g => g.GroupIndex));
        Assert.Equal(11, data.TotalObservations);
        Assert.Equal(11, data.TotalSubjects);
        Assert.Equal(0, data.TotalOutliers);
        Assert.Equal(0, data.SkippedCount);
        Assert.False(data.HasBaselineFlag);
        Assert.False(data.BaselineOnly);
        AssertClose(1.905544, data.MinValue);
        AssertClose(37.026694, data.MaxValue);
        AssertClose(8.213552, data.PooledQ1);
        AssertClose(20.073922, data.PooledMedian);
        AssertClose(27.498973, data.PooledQ3);

        var qd = data.Groups[0];
        Assert.Equal(3, qd.ObservationCount);
        Assert.Equal(3, qd.SubjectCount);
        Assert.Equal(3, qd.Values.Count);
        AssertClose(5.05954825462, qd.Values[0], 1e-9);
        AssertClose(11.3675564682, qd.Values[1], 1e-9);
        AssertClose(37.0266940452, qd.Values[2], 1e-9);
        AssertClose(5.059548, qd.Min);
        AssertClose(8.213552, qd.Q1);
        AssertClose(11.367556, qd.Median);
        AssertClose(24.197125, qd.Q3);
        AssertClose(37.026694, qd.Max);
        AssertClose(5.059548, qd.LowerWhisker);
        AssertClose(37.026694, qd.UpperWhisker);
        AssertClose(17.817933, qd.Mean);
        AssertClose(15.983573, qd.Iqr);
        Assert.Empty(qd.Outliers);
        Assert.False(qd.HasOutliers);

        var bid = data.Groups[1];
        Assert.Equal(5, bid.ObservationCount);
        AssertClose(16.295688, bid.Q1);
        AssertClose(20.073922, bid.Median);
        AssertClose(31.474333, bid.Q3);
        AssertClose(4.895277, bid.LowerWhisker);
        AssertClose(35.055441, bid.UpperWhisker);
        AssertClose(21.558932, bid.Mean);

        var high = data.Groups[2];
        Assert.Equal(3, high.ObservationCount);
        AssertClose(1.905544, high.Min);
        AssertClose(12.073922, high.Q1);
        AssertClose(22.242300, high.Median);
        AssertClose(23.523614, high.Max);
        AssertClose(15.890486, high.Mean);
        Assert.Equal("15.89 months", data.FormatValueWithUnit(high.Mean));
    }

    [Fact]
    public void Build_AdtrSumdiam_DetectsOutliersBeyondWhiskers()
    {
        var data = BoxBuilder.Build(Adtr(), new BoxPlotRequest("SUMDIAM")).Data!;

        Assert.True(data.HasBaselineFlag);
        Assert.False(data.BaselineOnly);
        Assert.Equal("mm", data.ValueUnit);
        Assert.Equal(75, data.TotalObservations);
        Assert.Equal(12, data.TotalSubjects);
        Assert.Equal(9, data.TotalOutliers);
        Assert.Equal([25, 34, 16], data.Groups.Select(g => g.ObservationCount).ToArray());
        Assert.Equal([3, 6, 3], data.Groups.Select(g => g.SubjectCount).ToArray());

        var qd = data.Groups[0];
        AssertClose(6.8, qd.Min);
        AssertClose(7.8, qd.Q1);
        AssertClose(9.0, qd.Median);
        AssertClose(14.0, qd.Q3);
        AssertClose(162.8, qd.Max);
        AssertClose(6.8, qd.LowerWhisker);
        AssertClose(21.6, qd.UpperWhisker);
        Assert.Equal([27d, 134.1, 162.8], qd.Outliers.ToArray());

        var bid = data.Groups[1];
        AssertClose(15.4, bid.LowerWhisker);
        AssertClose(25.3, bid.UpperWhisker);
        Assert.Equal([48.2, 65.6, 105.8, 116.8], bid.Outliers.ToArray());

        var high = data.Groups[2];
        AssertClose(16.1, high.LowerWhisker);
        AssertClose(31.5, high.UpperWhisker);
        Assert.Equal([78.3, 82.8], high.Outliers.ToArray());
    }

    [Fact]
    public void Build_BaselineOnly_KeepsAblflYesRecords()
    {
        var data = BoxBuilder.Build(Adtr(), new BoxPlotRequest("SUMDIAM", BaselineOnly: true)).Data!;

        Assert.True(data.HasBaselineFlag);
        Assert.True(data.BaselineOnly);
        Assert.Equal(12, data.TotalObservations);
        Assert.Equal(12, data.TotalSubjects);
        Assert.Equal(1, data.TotalOutliers);
        Assert.Equal([3, 6, 3], data.Groups.Select(g => g.ObservationCount).ToArray());

        var qd = data.Groups[0];
        AssertClose(15.7, qd.Min);
        AssertClose(18.65, qd.Q1);
        AssertClose(21.6, qd.Median);
        AssertClose(77.85, qd.Q3);
        AssertClose(134.1, qd.Max);
        Assert.Empty(qd.Outliers);

        var bid = data.Groups[1];
        AssertClose(18.75, bid.Q1);
        AssertClose(24.8, bid.Median);
        AssertClose(42.475, bid.Q3);
        AssertClose(15.4, bid.LowerWhisker);
        AssertClose(48.2, bid.UpperWhisker);
        Assert.Equal([105.8], bid.Outliers.ToArray());

        AssertClose(18.55, data.PooledQ1);
        AssertClose(24.8, data.PooledMedian);
        AssertClose(55.725, data.PooledQ3);
    }

    [Fact]
    public void Build_ComputesType7QuartilesWhiskersAndOutliersOnSyntheticData()
    {
        var table = TestTables.Create(
            "ADVS",
            ("USUBJID", false, ["S1", "S2", "S3", "S4", "S5", "S6", "S7", "S8", "S9", "S10"]),
            ("PARAMCD", false, ["VAL", "VAL", "VAL", "VAL", "VAL", "VAL", "VAL", "VAL", "VAL", "VAL"]),
            ("PARAM", false, ["Test Value (cm)", "Test Value (cm)", "Test Value (cm)", "Test Value (cm)", "Test Value (cm)", "Test Value (cm)", "Test Value (cm)", "Test Value (cm)", "Test Value (cm)", "Test Value (cm)"]),
            ("AVAL", true, [1d, 2d, 3d, 4d, 5d, 6d, 7d, 8d, 9d, 100d]));

        var result = BoxBuilder.Build(table, new BoxPlotRequest("VAL"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("全部受试者", data.GroupVariable);
        var group = Assert.Single(data.Groups);
        Assert.Equal("全部受试者", group.Group);
        Assert.Equal(10, group.ObservationCount);
        Assert.Equal(10, group.SubjectCount);
        AssertClose(1d, group.Min);
        AssertClose(3.25, group.Q1);
        AssertClose(5.5, group.Median);
        AssertClose(7.75, group.Q3);
        AssertClose(4.5, group.Iqr);
        AssertClose(100d, group.Max);
        AssertClose(1d, group.LowerWhisker);
        AssertClose(9d, group.UpperWhisker);
        AssertClose(14.5, group.Mean);
        Assert.Equal([100d], group.Outliers.ToArray());
        Assert.Equal("Test Value (cm)", data.ParameterName);
        Assert.Equal("cm", data.ValueUnit);
        Assert.False(data.HasBaselineFlag);
    }

    [Fact]
    public void Build_GroupsByTreatmentNumber_AndSkipsMissingValues()
    {
        var table = TestTables.Create(
            "ADVS",
            ("USUBJID", false, ["S1", "S2", "S3", "S4", "S5", "S6"]),
            ("TRTP", false, ["高剂量", "低剂量", "高剂量", "低剂量", "高剂量", "低剂量"]),
            ("TRTPN", true, [2d, 1d, 2d, 1d, 2d, 1d]),
            ("PARAMCD", false, ["VAL", "VAL", "VAL", "VAL", "VAL", "VAL"]),
            ("AVAL", true, [10d, 1d, null, 2d, 30d, 3d]));

        var result = BoxBuilder.Build(table, new BoxPlotRequest("VAL"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal(["低剂量", "高剂量"], data.Groups.Select(g => g.Group));
        Assert.Equal([3, 2], data.Groups.Select(g => g.ObservationCount).ToArray());
        Assert.Equal(5, data.TotalObservations);
        Assert.Equal(5, data.TotalSubjects);
        Assert.Equal(1, data.SkippedCount);
        Assert.Equal("低剂量", data.Groups[0].Group);
        AssertClose(2d, data.Groups[0].Median);
        AssertClose(20d, data.Groups[1].Median);
        Assert.Equal([1d, 2d, 3d], data.Groups[0].Values.ToArray());
        Assert.Equal([10d, 30d], data.Groups[1].Values.ToArray());
    }

    [Fact]
    public void Build_BaselineOnlyWithoutFlagColumn_FallsBackToAllRecords()
    {
        var table = TestTables.Create(
            "ADVS",
            ("USUBJID", false, ["S1", "S2"]),
            ("PARAMCD", false, ["VAL", "VAL"]),
            ("AVAL", true, [1d, 2d]));

        var data = BoxBuilder.Build(table, new BoxPlotRequest("VAL", BaselineOnly: true)).Data!;

        Assert.False(data.HasBaselineFlag);
        Assert.False(data.BaselineOnly);
        Assert.Equal(2, data.TotalObservations);
    }

    [Fact]
    public void Build_BaselineOnly_ExcludesNonBaselineRecordsAndReportsMissingBaseline()
    {
        var table = TestTables.Create(
            "ADVS",
            ("USUBJID", false, ["S1", "S1", "S2", "S2"]),
            ("PARAMCD", false, ["VAL", "VAL", "VAL", "VAL"]),
            ("AVAL", true, [1d, 2d, 3d, 4d]),
            ("ABLFL", false, ["Y", null, null, null]));

        var data = BoxBuilder.Build(table, new BoxPlotRequest("VAL", BaselineOnly: true)).Data!;
        Assert.Equal(1, data.TotalObservations);
        Assert.True(data.BaselineOnly);
        AssertClose(1d, data.Groups[0].Median);

        var emptyTable = TestTables.Create(
            "ADVS",
            ("USUBJID", false, ["S1", "S2"]),
            ("PARAMCD", false, ["VAL", "VAL"]),
            ("AVAL", true, [1d, 2d]),
            ("ABLFL", false, [null, null]));
        var failure = BoxBuilder.Build(emptyTable, new BoxPlotRequest("VAL", BaselineOnly: true));
        Assert.False(failure.IsSuccess);
        Assert.Contains("ABLFL", failure.Error);
    }

    [Fact]
    public void Build_InvalidRequests_ReturnUserFacingErrors()
    {
        var missingTable = BoxBuilder.Build(Adsl(), new BoxPlotRequest("OS"));
        Assert.False(missingTable.IsSuccess);
        Assert.Contains("PARAMCD", missingTable.Error);

        var emptyCode = BoxBuilder.Build(Adtte(), new BoxPlotRequest(" "));
        Assert.False(emptyCode.IsSuccess);
        Assert.Contains("PARAMCD", emptyCode.Error);

        var unknownCode = BoxBuilder.Build(Adtte(), new BoxPlotRequest("NOPE"));
        Assert.False(unknownCode.IsSuccess);
        Assert.Contains("NOPE", unknownCode.Error);

        var allMissing = TestTables.Create(
            "ADVS",
            ("USUBJID", false, ["S1", "S2"]),
            ("PARAMCD", false, ["VAL", "VAL"]),
            ("AVAL", true, [null, null]));
        var missingValues = BoxBuilder.Build(allMissing, new BoxPlotRequest("VAL"));
        Assert.False(missingValues.IsSuccess);
        Assert.Contains("数值记录", missingValues.Error);
    }
}
