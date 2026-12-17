using StatFigure.Core.Adam;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Waterfall;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Core.Tests;

public class WaterfallBuilderTests
{
    private static XptTable Adtr() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtr.xpt"));

    private static XptTable Adrs() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adrs.xpt"));

    private static XptTable Adsl() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adsl.xpt"));

    [Fact]
    public void CanBuild_AndDetect_RecognizeAdtr()
    {
        var adtr = Adtr();

        Assert.True(WaterfallBuilder.CanBuild(adtr));
        Assert.Equal(AdamDatasetKind.Adtr, AdamDatasetDetector.Detect(adtr));
        Assert.Equal("ADTR", AdamDatasetDetector.ShortName(AdamDatasetKind.Adtr));
        Assert.Contains("ADTR", AdamDatasetDetector.DisplayName(AdamDatasetKind.Adtr));
        Assert.False(WaterfallBuilder.CanBuild(Adsl()));
        Assert.False(WaterfallBuilder.CanBuild(Adrs()));
    }

    [Fact]
    public void ListParameters_ListsOnlyEvaluableTumourParameters()
    {
        var options = WaterfallBuilder.ListParameters(Adtr());

        var option = Assert.Single(options);
        Assert.Equal("SUMDIAM", option.Code);
        Assert.Equal("Sum of Diameter (mm)", option.Name);
        Assert.Equal(12, option.Count);
        Assert.Empty(WaterfallBuilder.ListParameters(Adsl()));
    }

    [Fact]
    public void Build_Sumdiam_KeepsBestPercentChangePerSubjectSortedDescending()
    {
        var result = WaterfallBuilder.Build(Adtr(), new WaterfallRequest("SUMDIAM"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("ADTR", data.DatasetName);
        Assert.Equal("SUMDIAM", data.ParameterCode);
        Assert.Equal("Sum of Diameter (mm)", data.ParameterName);
        Assert.Equal("mm", data.ValueUnit);
        Assert.Equal("TRTP", data.GroupVariable);
        Assert.Equal(12, data.Subjects.Count);
        Assert.Equal(0, data.ExcludedCount);
        Assert.Equal(63, data.Subjects.Sum(s => s.AssessmentCount));

        var changes = data.Subjects.Select(s => s.PercentChange).ToArray();
        Assert.Equal(changes.OrderByDescending(c => c), changes);
        Assert.Equal("01008", data.Subjects[0].SubjectId);
        Assert.Equal(48.701, data.Subjects[0].PercentChange, 3);
        Assert.Equal(22.9, data.Subjects[0].BestValue, 3);
        Assert.Equal(15.4, data.Subjects[0].Baseline, 3);
        Assert.Equal(7.5, data.Subjects[0].Change, 3);
        Assert.Equal(48.701, data.MaxPercentChange, 3);

        var last = data.Subjects[^1];
        Assert.Equal("01001", last.SubjectId);
        Assert.Equal(-56.688, last.PercentChange, 3);
        Assert.Equal(6.8, last.BestValue, 3);
        Assert.Equal(15.7, last.Baseline, 3);
        Assert.Equal(-8.9, last.Change, 3);
        Assert.Equal("Tumor Assessment W104", last.Visit);
        Assert.NotNull(last.Date);
        Assert.NotNull(last.StudyDay);
        Assert.Equal(-56.688, data.MinPercentChange, 3);
        Assert.Equal(4.648711, data.MedianPercentChange, 6);
        Assert.Equal("RGT-419B-102-01001", last.UniqueId);
    }

    [Fact]
    public void Build_Sumdiam_GroupsFollowTreatmentNumberOrder()
    {
        var data = WaterfallBuilder.Build(Adtr(), new WaterfallRequest("SUMDIAM")).Data!;

        var groups = data.Subjects
            .GroupBy(s => s.Group)
            .ToDictionary(g => g.Key, g => (Index: g.First().GroupIndex, Count: g.Count()));
        Assert.Equal(3, groups.Count);
        Assert.Equal(0, groups["150 mg QD"].Index);
        Assert.Equal(1, groups["150 mg BID"].Index);
        Assert.Equal(2, groups["200 mg BID"].Index);
        Assert.Equal(3, groups["150 mg QD"].Count);
        Assert.Equal(6, groups["150 mg BID"].Count);
        Assert.Equal(3, groups["200 mg BID"].Count);
    }

    [Fact]
    public void Build_WithoutAdrs_DerivesCategoriesFromRecistThresholds()
    {
        var data = WaterfallBuilder.Build(Adtr(), new WaterfallRequest("SUMDIAM")).Data!;

        Assert.False(data.HasResponseMapping);
        Assert.Null(data.ResponseDatasetName);
        Assert.Equal(0, data.ResponseMatchedCount);
        Assert.Equal(12, data.ResponseDerivedCount);
        Assert.Equal(0, data.CountCategory(ResponseCategory.CompleteResponse));
        Assert.Equal(1, data.CountCategory(ResponseCategory.PartialResponse));
        Assert.Equal(7, data.CountCategory(ResponseCategory.StableDisease));
        Assert.Equal(4, data.CountCategory(ResponseCategory.ProgressiveDisease));
        Assert.Equal(0, data.CountCategory(ResponseCategory.NotEvaluable));
        Assert.All(data.Subjects, s => Assert.False(s.CategoryFromResponse));

        var byId = data.Subjects.ToDictionary(s => s.SubjectId);
        Assert.Equal(ResponseCategory.PartialResponse, byId["01001"].Category);
        Assert.Equal(ResponseCategory.StableDisease, byId["01007"].Category);
        Assert.Equal(ResponseCategory.ProgressiveDisease, byId["01002"].Category);
        Assert.Equal(ResponseCategory.ProgressiveDisease, byId["01006"].Category);
        Assert.Equal("PR", byId["01001"].ResponseCode);
        Assert.Equal("部分缓解", byId["01001"].ResponseLabel);
    }

    [Fact]
    public void Build_WithAdrs_UsesBestRespAndFallsBackForUnmatchedSubjects()
    {
        var data = WaterfallBuilder.Build(Adtr(), new WaterfallRequest("SUMDIAM"), Adrs()).Data!;

        Assert.True(data.HasResponseMapping);
        Assert.Equal("ADRS", data.ResponseDatasetName);
        Assert.Equal("BESTRESP", data.ResponseParameterCode);
        Assert.Equal(11, data.ResponseMatchedCount);
        Assert.Equal(1, data.ResponseDerivedCount);
        Assert.Equal(0, data.CountCategory(ResponseCategory.CompleteResponse));
        Assert.Equal(1, data.CountCategory(ResponseCategory.PartialResponse));
        Assert.Equal(6, data.CountCategory(ResponseCategory.StableDisease));
        Assert.Equal(5, data.CountCategory(ResponseCategory.ProgressiveDisease));
        Assert.Equal(0, data.CountCategory(ResponseCategory.NotEvaluable));

        var byId = data.Subjects.ToDictionary(s => s.SubjectId);
        Assert.Equal(ResponseCategory.PartialResponse, byId["01001"].Category);
        Assert.True(byId["01001"].CategoryFromResponse);

        // ADRS keeps 01007 as SD even though threshold inference would not change it, and upgrades 01015 to PD.
        Assert.Equal(ResponseCategory.StableDisease, byId["01007"].Category);
        Assert.True(byId["01007"].CategoryFromResponse);
        Assert.Equal(ResponseCategory.ProgressiveDisease, byId["01015"].Category);
        Assert.True(byId["01015"].CategoryFromResponse);
        Assert.Equal(ResponseCategory.StableDisease, byId["01004"].Category);

        // 01006 has no BESTRESP record, so its category falls back to thresholds.
        Assert.Equal(ResponseCategory.ProgressiveDisease, byId["01006"].Category);
        Assert.False(byId["01006"].CategoryFromResponse);
    }

    [Fact]
    public void Build_InvalidRequests_FailWithUserFacingMessages()
    {
        var adtr = Adtr();

        var unknown = WaterfallBuilder.Build(adtr, new WaterfallRequest("XYZ"));
        Assert.False(unknown.IsSuccess);
        Assert.Contains("XYZ", unknown.Error);

        var blank = WaterfallBuilder.Build(adtr, new WaterfallRequest("  "));
        Assert.False(blank.IsSuccess);
        Assert.Contains("PARAMCD", blank.Error);

        var baselineOnly = WaterfallBuilder.Build(adtr, new WaterfallRequest("TUMSTATE"));
        Assert.False(baselineOnly.IsSuccess);
        Assert.Contains("TUMSTATE", baselineOnly.Error);
        Assert.Contains("基线后", baselineOnly.Error);

        var noChangeSource = WaterfallBuilder.Build(Adsl(), new WaterfallRequest("SUMDIAM"));
        Assert.False(noChangeSource.IsSuccess);
        Assert.Contains("PARAMCD", noChangeSource.Error);
        Assert.Contains("BASE", noChangeSource.Error);
    }

    [Fact]
    public void DataFormatters_FormatPercentagesAndMeasurements()
    {
        Assert.Equal("+48.70%", WaterfallPlotData.FormatPercent(48.701));
        Assert.Equal("-56.69%", WaterfallPlotData.FormatPercent(-56.688));
        Assert.Equal("0.00%", WaterfallPlotData.FormatPercent(0d));
        Assert.Equal("+48.7%", WaterfallPlotData.FormatPercentCompact(48.701));
        Assert.Equal("-56.7%", WaterfallPlotData.FormatPercentCompact(-56.688));
        Assert.Equal("-30%", WaterfallPlotData.FormatTickPercent(-30d));
        Assert.Equal("0%", WaterfallPlotData.FormatTickPercent(0d));
        Assert.Equal("12.5%", WaterfallPlotData.FormatTickPercent(12.5d));

        var data = WaterfallBuilder.Build(Adtr(), new WaterfallRequest("SUMDIAM")).Data!;
        Assert.Equal("15.7 mm", data.FormatValueWithUnit(15.7));
        Assert.Equal("-8.9 mm", data.FormatValueWithUnit(-8.9, signed: true));
        Assert.Equal("+7.5 mm", data.FormatValueWithUnit(7.5, signed: true));
    }
}
