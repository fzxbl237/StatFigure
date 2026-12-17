using StatFigure.Core.Charts.Forest;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Core.Tests;

public class ForestBuilderTests
{
    private static XptTable Adtte() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtte.xpt"));

    private static XptTable Adsl() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adsl.xpt"));

    private static XptTable Adtr() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtr.xpt"));

    private static void AssertClose(double expected, double? actual, double tolerance = 1e-6)
    {
        Assert.NotNull(actual);
        Assert.InRange(Math.Abs(expected - actual!.Value), 0d, tolerance);
    }

    [Fact]
    public void CanBuild_RecognizesOnlyAdtte()
    {
        Assert.True(ForestBuilder.CanBuild(Adtte()));
        Assert.False(ForestBuilder.CanBuild(Adsl()));
        Assert.False(ForestBuilder.CanBuild(Adtr()));
    }

    [Fact]
    public void ListParameters_ListsOnlyParametersWithTwoTreatmentGroups()
    {
        var options = ForestBuilder.ListParameters(Adtte());

        Assert.Equal(["PFS", "OS"], options.Select(o => o.Code));
        Assert.Equal(["Progression-Free Survival (months)", "Overall Survival (months)"], options.Select(o => o.Name));
        Assert.Equal([6, 6], options.Select(o => o.Count));
        Assert.Empty(ForestBuilder.ListParameters(Adsl()));
    }

    [Fact]
    public void Build_OsDefault_ComputesOverallPetoHazardRatio()
    {
        var result = ForestBuilder.Build(Adtte(), new ForestRequest("OS"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("ADTTE", data.DatasetName);
        Assert.Equal("OS", data.ParameterCode);
        Assert.Equal("Overall Survival (months)", data.ParameterName);
        Assert.Equal("TRTP", data.GroupVariable);
        Assert.Equal(["150 mg QD", "150 mg BID", "200 mg BID"], data.Groups);
        Assert.Equal("200 mg BID", data.ExperimentalGroup);
        Assert.Equal("150 mg QD", data.ReferenceGroup);
        Assert.Equal("200 mg BID vs 150 mg QD", data.ComparisonLabel);
        Assert.Null(data.SubgroupDatasetName);
        Assert.Equal(0, data.ExcludedCount);
        Assert.Empty(data.Dimensions);
        Assert.False(data.HasSubgroups);

        var overall = data.Overall;
        Assert.True(overall.IsOverall);
        Assert.Equal("总体", overall.Label);
        Assert.Equal(2, overall.ExperimentalEvents);
        Assert.Equal(3, overall.ExperimentalTotal);
        Assert.Equal(2, overall.ReferenceEvents);
        Assert.Equal(3, overall.ReferenceTotal);
        Assert.Equal(4, overall.Events);
        Assert.Equal(6, overall.Total);
        Assert.True(overall.IsEstimable);
        AssertClose(0.933062, overall.HazardRatio);
        AssertClose(0.126520, overall.LowerLimit);
        AssertClose(6.881142, overall.UpperLimit);
        AssertClose(-0.069284, overall.LogHazardRatio);
        AssertClose(1.019441, overall.StandardError);
        AssertClose(0.945815, overall.LogRankP);
        AssertClose(0.962222, overall.Weight, 1e-5);
        Assert.Null(overall.InteractionP);

        Assert.Equal(6, data.TotalSubjects);
        Assert.Equal(4, data.TotalEvents);
        Assert.Equal(3, data.ExperimentalSubjects);
        Assert.Equal(3, data.ReferenceSubjects);
        Assert.Equal(0, data.DimensionCount);
        Assert.Equal(0, data.StratumCount);
        Assert.Equal("200 mg BID vs 150 mg QD · 0.93 (0.13–6.88)", data.SummaryText);
        Assert.Equal(["总体"], data.Rows.Select(r => r.Label));
        Assert.True(data.Rows[0].IsOverall);
    }

    [Fact]
    public void Build_PfsDefault_ComputesOverallHazardRatio()
    {
        var data = ForestBuilder.Build(Adtte(), new ForestRequest("PFS")).Data!;

        Assert.Equal("PFS", data.ParameterCode);
        Assert.Equal("Progression-Free Survival (months)", data.ParameterName);
        Assert.Equal("200 mg BID", data.ExperimentalGroup);
        Assert.Equal("150 mg QD", data.ReferenceGroup);
        Assert.Equal(2, data.Overall.ExperimentalEvents);
        Assert.Equal(3, data.Overall.ExperimentalTotal);
        Assert.Equal(3, data.Overall.ReferenceEvents);
        Assert.Equal(3, data.Overall.ReferenceTotal);
        AssertClose(1.040866, data.Overall.HazardRatio);
        AssertClose(0.121431, data.Overall.LowerLimit);
        AssertClose(8.921991, data.Overall.UpperLimit);
        AssertClose(0.970852, data.Overall.LogRankP);
    }

    [Fact]
    public void Build_OsWithAdsl_AddsSubgroupsFromSubjectLevelTable()
    {
        var result = ForestBuilder.Build(Adtte(), new ForestRequest("OS", "150 mg BID", "150 mg QD"), Adsl());

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("150 mg BID", data.ExperimentalGroup);
        Assert.Equal("150 mg QD", data.ReferenceGroup);
        Assert.Equal("ADSL", data.SubgroupDatasetName);
        Assert.Equal(2, data.DimensionCount);
        Assert.Equal(["年龄", "研究部分"], data.Dimensions.Select(d => d.Title));
        Assert.Equal(4, data.StratumCount);
        Assert.Equal(0, data.TestedDimensionCount);

        var overall = data.Overall;
        Assert.Equal(2, overall.ExperimentalEvents);
        Assert.Equal(5, overall.ExperimentalTotal);
        Assert.Equal(2, overall.ReferenceEvents);
        Assert.Equal(3, overall.ReferenceTotal);
        AssertClose(0.436148, overall.HazardRatio);
        AssertClose(0.052002, overall.LowerLimit);
        AssertClose(3.658044, overall.UpperLimit);
        AssertClose(-0.829774, overall.LogHazardRatio);
        AssertClose(1.085072, overall.StandardError);
        AssertClose(0.444440, overall.LogRankP);

        var age = data.Dimensions[0];
        Assert.Equal(["<65 岁", "≥65 岁"], age.Strata.Select(s => s.Label));
        Assert.All(age.Strata, s => Assert.Equal("年龄", s.Dimension));
        Assert.All(age.Strata, s => Assert.False(s.IsOverall));
        var young = age.Strata[0];
        Assert.Equal(2, young.ExperimentalEvents);
        Assert.Equal(4, young.ExperimentalTotal);
        Assert.Equal(2, young.ReferenceEvents);
        Assert.Equal(3, young.ReferenceTotal);
        AssertClose(0.436148, young.HazardRatio);
        AssertClose(0.052002, young.LowerLimit);
        AssertClose(3.658044, young.UpperLimit);
        AssertClose(0.444440, young.LogRankP);
        Assert.Null(young.InteractionP);
        var old = age.Strata[1];
        Assert.Equal(0, old.ExperimentalEvents);
        Assert.Equal(1, old.ExperimentalTotal);
        Assert.Equal(0, old.ReferenceEvents);
        Assert.Equal(0, old.ReferenceTotal);
        Assert.False(old.IsEstimable);
        Assert.Null(old.HazardRatio);
        Assert.Null(old.LowerLimit);
        Assert.Null(old.LogRankP);
        Assert.Null(age.InteractionP);
        Assert.Null(age.InteractionChiSquare);
        Assert.Equal(1, age.EstimableStratumCount);

        var part = data.Dimensions[1];
        Assert.Equal(["Dose Escalation", "MTD/RP2D Dose Case Expansion"], part.Strata.Select(s => s.Label));
        var escalation = part.Strata[0];
        Assert.Equal(1, escalation.ExperimentalEvents);
        Assert.Equal(3, escalation.ExperimentalTotal);
        Assert.Equal(2, escalation.ReferenceEvents);
        Assert.Equal(3, escalation.ReferenceTotal);
        AssertClose(0.451296, escalation.HazardRatio);
        AssertClose(0.044243, escalation.LowerLimit);
        AssertClose(4.603357, escalation.UpperLimit);
        AssertClose(0.501928, escalation.LogRankP);
        var expansion = part.Strata[1];
        Assert.Equal(1, expansion.ExperimentalEvents);
        Assert.Equal(2, expansion.ExperimentalTotal);
        Assert.Equal(0, expansion.ReferenceEvents);
        Assert.Equal(0, expansion.ReferenceTotal);
        Assert.False(expansion.IsEstimable);

        Assert.Equal(
            ["总体", "年龄", "<65 岁", "≥65 岁", "研究部分", "Dose Escalation", "MTD/RP2D Dose Case Expansion"],
            data.Rows.Select(r => r.Label));
        Assert.Equal([false, true, false, false, true, false, false], data.Rows.Select(r => r.IsHeader));

        AssertClose(0.044243, data.MinLowerLimit);
        AssertClose(4.603357, data.MaxUpperLimit);
        Assert.Equal("150 mg BID vs 150 mg QD · 0.44 (0.05–3.66)", data.SummaryText);
    }

    [Fact]
    public void Build_WithoutAdsl_ReadsSubgroupsFromAdtteOnly()
    {
        var result = ForestBuilder.Build(Adtte(), new ForestRequest("OS", "150 mg BID", "150 mg QD"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Null(data.SubgroupDatasetName);
        var dimension = Assert.Single(data.Dimensions);
        Assert.Equal("研究部分", dimension.Title);
        Assert.Equal(["Dose Escalation", "MTD/RP2D Dose Case Expansion"], dimension.Strata.Select(s => s.Label));
        AssertClose(0.451296, dimension.Strata[0].HazardRatio);
    }

    [Fact]
    public void Build_InteractionTest_UsesInverseVarianceWeightsAcrossEstimableStrata()
    {
        var table = TestTables.Create(
            "ADTTE",
            ("USUBJID", false, ["P1", "P2", "P3", "P4", "D1", "D2", "D3", "D4"]),
            ("TRTP", false, ["安慰剂", "安慰剂", "安慰剂", "安慰剂", "试验药", "试验药", "试验药", "试验药"]),
            ("SEX", false, ["F", "F", "M", "M", "F", "F", "M", "M"]),
            ("PARAMCD", false, ["OS", "OS", "OS", "OS", "OS", "OS", "OS", "OS"]),
            ("PARAM", false, ["Overall Survival (months)", "Overall Survival (months)", "Overall Survival (months)", "Overall Survival (months)", "Overall Survival (months)", "Overall Survival (months)", "Overall Survival (months)", "Overall Survival (months)"]),
            ("AVAL", true, [5d, 10d, 3d, 10d, 5d, 10d, 1d, 10d]),
            ("CNSR", true, [0d, 1d, 0d, 1d, 0d, 1d, 0d, 1d]));

        var result = ForestBuilder.Build(table, new ForestRequest("OS"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal(["安慰剂", "试验药"], data.Groups);
        Assert.Equal("试验药", data.ExperimentalGroup);
        Assert.Equal("安慰剂", data.ReferenceGroup);

        var dimension = Assert.Single(data.Dimensions);
        Assert.Equal("性别", dimension.Title);
        Assert.Equal(["女性", "男性"], dimension.Strata.Select(s => s.Label));

        var female = dimension.Strata[0];
        Assert.Equal(1, female.ExperimentalEvents);
        Assert.Equal(2, female.ExperimentalTotal);
        Assert.Equal(1, female.ReferenceEvents);
        Assert.Equal(2, female.ReferenceTotal);
        AssertClose(1.0, female.HazardRatio, 1e-9);
        AssertClose(Math.Sqrt(3d), female.StandardError, 1e-9);
        AssertClose(0d, female.LogHazardRatio, 1e-9);

        var male = dimension.Strata[1];
        Assert.Equal(1, male.ExperimentalEvents);
        Assert.Equal(2, male.ExperimentalTotal);
        Assert.Equal(1, male.ReferenceEvents);
        Assert.Equal(2, male.ReferenceTotal);
        AssertClose(0.352941, male.LogHazardRatio, 1e-5);
        AssertClose(1.455214, male.StandardError, 1e-5);
        AssertClose(1.423247, male.HazardRatio, 1e-5);

        Assert.Equal(2, dimension.EstimableStratumCount);
        AssertClose(0.024341, dimension.InteractionChiSquare, 1e-5);
        AssertClose(0.876021, dimension.InteractionP ?? double.NaN, 1e-4);
        AssertClose(dimension.InteractionP!.Value, female.InteractionP);
        AssertClose(dimension.InteractionP.Value, male.InteractionP);
        Assert.Equal(1, data.TestedDimensionCount);
    }

    [Fact]
    public void Build_InvalidRequests_ReturnUserFacingErrors()
    {
        var singleGroup = ForestBuilder.Build(Adtte(), new ForestRequest("DOR"));
        Assert.False(singleGroup.IsSuccess);
        Assert.Contains("至少需要两个治疗组", singleGroup.Error);

        var sameGroup = ForestBuilder.Build(Adtte(), new ForestRequest("OS", "150 mg QD", "150 mg QD"));
        Assert.False(sameGroup.IsSuccess);
        Assert.Equal("试验组与参照组不能相同，请选择两个不同的治疗组。", sameGroup.Error);

        var unknown = ForestBuilder.Build(Adtte(), new ForestRequest("OS", "900 mg QID", "150 mg QD"));
        Assert.False(unknown.IsSuccess);
        Assert.Contains("900 mg QID", unknown.Error);

        var emptyCode = ForestBuilder.Build(Adtte(), new ForestRequest(" "));
        Assert.False(emptyCode.IsSuccess);
        Assert.Contains("PARAMCD", emptyCode.Error);

        var unknownCode = ForestBuilder.Build(Adtte(), new ForestRequest("XYZ"));
        Assert.False(unknownCode.IsSuccess);
        Assert.Contains("XYZ", unknownCode.Error);

        var wrongTable = ForestBuilder.Build(Adsl(), new ForestRequest("OS"));
        Assert.False(wrongTable.IsSuccess);
        Assert.Contains("PARAMCD", wrongTable.Error);
    }

    [Fact]
    public void Formatting_HandlesEstimableAndMissingValues()
    {
        var row = new ForestRow
        {
            Label = "x",
            HazardRatio = 0.933062,
            LowerLimit = 0.12652,
            UpperLimit = 6.881142,
        };

        Assert.Equal("0.93 (0.13–6.88)", ForestPlotData.FormatHazardRatioCi(row));
        Assert.Equal("0.13–6.88", ForestPlotData.FormatCi(row));
        Assert.Equal("2/3", ForestPlotData.FormatEvents(2, 3));

        var missing = new ForestRow { Label = "y" };
        Assert.False(missing.IsEstimable);
        Assert.Equal("NE", ForestPlotData.FormatHazardRatioCi(missing));
        Assert.Equal("NE", ForestPlotData.FormatCi(missing));

        Assert.Equal("0.444", ForestPlotData.FormatP(0.44444));
        Assert.Equal("<0.001", ForestPlotData.FormatP(0.0004));
        Assert.Equal("1.000", ForestPlotData.FormatP(1.0));
        Assert.Equal("—", ForestPlotData.FormatP(null));
    }
}
