using StatFigure.Core.Charts.Box;
using StatFigure.Core.Charts.Forest;
using StatFigure.Core.Charts.Km;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Spider;
using StatFigure.Core.Charts.Waterfall;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Core.Tests;

public class GroupVariableTests
{
    private static XptTable Adtte() => TestTables.Create(
        "ADTTE",
        ("USUBJID", false, ["S1", "S2", "S3", "S4"]),
        ("PARAMCD", false, ["OS", "OS", "OS", "OS"]),
        ("PARAM", false, ["Overall Survival (months)", "Overall Survival (months)", "Overall Survival (months)", "Overall Survival (months)"]),
        ("AVAL", true, [10d, 20d, 30d, 40d]),
        ("CNSR", true, [0d, 1d, 0d, 1d]),
        ("TRTP", false, ["A", "A", "B", "B"]),
        ("TRTPN", true, [1d, 1d, 2d, 2d]),
        ("SEX", false, ["F", "M", "F", "M"]),
        ("SEXN", true, [2d, 1d, 2d, 1d]));

    private static XptTable Adtr() => TestTables.Create(
        "ADTR",
        ("USUBJID", false, ["S1", "S2", "S3"]),
        ("PARAMCD", false, ["SUMDIAM", "SUMDIAM", "SUMDIAM"]),
        ("PARAM", false, ["Sum of Diameter (mm)", "Sum of Diameter (mm)", "Sum of Diameter (mm)"]),
        ("AVAL", true, [50d, 60d, 70d]),
        ("BASE", true, [100d, 100d, 100d]),
        ("CHG", true, [-50d, -40d, -30d]),
        ("PCHG", true, [-50d, -40d, -30d]),
        ("ABLFL", false, ["N", "N", "N"]),
        ("TRTP", false, ["A", "A", "B"]),
        ("SEX", false, ["F", "M", "M"]));

    private static XptTable AdtrAsset() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtr.xpt"));

    [Fact]
    public void PoolPlot_DefaultGroupVariable_StillUsesTreatment()
    {
        var data = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("OS")).Data!;

        Assert.Equal("TRTP", data.GroupVariable);
        Assert.Equal(["A", "B"], data.Groups.Select(g => g.Name));
    }

    [Fact]
    public void PoolPlot_ExplicitGroupVariable_GroupsByThatColumn()
    {
        var data = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("OS", GroupVariable: "SEX")).Data!;

        Assert.Equal("SEX", data.GroupVariable);
        Assert.Equal(["F", "M"], data.Groups.Select(g => g.Name));
        Assert.Equal([2, 2], data.Groups.Select(g => g.Count));
        Assert.Equal(["S3", "S1"], data.Subjects.Where(s => s.Group == "F").Select(s => s.SubjectId));
        Assert.Equal(["S4", "S2"], data.Subjects.Where(s => s.Group == "M").Select(s => s.SubjectId));
        Assert.All(data.Subjects.Where(s => s.Group == "F"), s => Assert.Equal(0, s.GroupIndex));
        Assert.All(data.Subjects.Where(s => s.Group == "M"), s => Assert.Equal(1, s.GroupIndex));
    }

    [Fact]
    public void PoolPlot_NumericGroupVariable_UsesFormattedDisplayText()
    {
        var data = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("OS", GroupVariable: "SEXN")).Data!;

        Assert.Equal("SEXN", data.GroupVariable);
        Assert.Equal(["2", "1"], data.Groups.Select(g => g.Name));
        Assert.Equal([2, 2], data.Groups.Select(g => g.Count));
    }

    [Fact]
    public void PoolPlot_UnknownGroupVariable_FallsBackToTreatment()
    {
        var data = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("OS", GroupVariable: "NO_SUCH")).Data!;

        Assert.Equal("TRTP", data.GroupVariable);
        Assert.Equal(["A", "B"], data.Groups.Select(g => g.Name));
    }

    [Fact]
    public void Km_ExplicitGroupVariable_SplitsCurvesByGroup()
    {
        var result = KmBuilder.Build(Adtte(), new KmRequest("OS", "SEX"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("SEX", data.GroupVariable);
        Assert.Equal(["F", "M"], data.Groups.Select(g => g.Name));
        Assert.All(data.Groups, g => Assert.Equal(2, g.SubjectCount));
    }

    [Fact]
    public void Box_ExplicitGroupVariable_GroupsBoxes()
    {
        var result = BoxBuilder.Build(Adtte(), new BoxPlotRequest("OS", false, "SEX"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("SEX", data.GroupVariable);
        Assert.Equal(["F", "M"], data.Groups.Select(g => g.Group));
        Assert.Equal([2, 2], data.Groups.Select(g => g.SubjectCount));
    }

    [Fact]
    public void Waterfall_ExplicitGroupVariable_GroupsBars()
    {
        var result = WaterfallBuilder.Build(Adtr(), new WaterfallRequest("SUMDIAM", "SEX"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("SEX", data.GroupVariable);
        Assert.Equal(["M", "F"], data.Subjects.Select(s => s.Group).Distinct());
        Assert.Equal("M", data.Subjects[0].Group);
    }

    [Fact]
    public void Forest_ExplicitGroupVariable_UsesItForTheTwoArms()
    {
        var result = ForestBuilder.Build(Adtte(), new ForestRequest("OS", "F", "M", "SEX"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("SEX", data.GroupVariable);
        Assert.Equal(["F", "M"], data.Groups);
        Assert.Equal("F", data.ExperimentalGroup);
        Assert.Equal("M", data.ReferenceGroup);
        Assert.Equal(4, data.TotalSubjects);
    }

    [Fact]
    public void Spider_ExplicitGroupVariable_MatchesAutoDetectedTreatment()
    {
        var result = SpiderBuilder.Build(AdtrAsset(), new SpiderRequest("SUMDIAM", null, "TRTP"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("TRTP", data.GroupVariable);
        Assert.Equal(["150 mg QD", "150 mg BID", "200 mg BID"], data.Groups);
    }
}
