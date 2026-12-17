using StatFigure.Core.Adam;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Spider;
using StatFigure.Core.Charts.Waterfall;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Core.Tests;

public class SpiderBuilderTests
{
    private static XptTable Adtr() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtr.xpt"));

    private static XptTable Adrs() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adrs.xpt"));

    private static XptTable Adsl() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adsl.xpt"));

    [Fact]
    public void CanBuild_AndDetect_RecognizeAdtr()
    {
        var adtr = Adtr();

        Assert.True(SpiderBuilder.CanBuild(adtr));
        Assert.True(WaterfallBuilder.CanBuild(adtr));
        Assert.Equal(AdamDatasetKind.Adtr, AdamDatasetDetector.Detect(adtr));
        Assert.False(SpiderBuilder.CanBuild(Adsl()));
        Assert.False(SpiderBuilder.CanBuild(Adrs()));
    }

    [Fact]
    public void ListParameters_ListsOnlyEvaluableTumourParameters()
    {
        var options = SpiderBuilder.ListParameters(Adtr());

        var option = Assert.Single(options);
        Assert.Equal("SUMDIAM", option.Code);
        Assert.Equal("Sum of Diameter (mm)", option.Name);
        Assert.Equal(12, option.Count);
        Assert.Empty(SpiderBuilder.ListParameters(Adsl()));
    }

    [Fact]
    public void Build_Sumdiam_KeepsBaselineAndLongitudinalPointsPerSubject()
    {
        var result = SpiderBuilder.Build(Adtr(), new SpiderRequest("SUMDIAM"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("ADTR", data.DatasetName);
        Assert.Equal("SUMDIAM", data.ParameterCode);
        Assert.Equal("Sum of Diameter (mm)", data.ParameterName);
        Assert.Equal("mm", data.ValueUnit);
        Assert.Equal("TRTP", data.GroupVariable);
        Assert.Equal(["150 mg QD", "150 mg BID", "200 mg BID"], data.Groups);
        Assert.Null(data.GroupFilter);
        Assert.False(data.IsFiltered);
        Assert.False(data.HasResponseMapping);
        Assert.Null(data.ResponseDatasetName);
        Assert.Equal(0, data.ResponseMatchedCount);
        Assert.Equal(12, data.ResponseDerivedCount);
        Assert.Equal(12, data.TotalSubjectCount);
        Assert.Equal(0, data.ExcludedCount);
        Assert.Equal(
            ["01001", "01002", "01003", "01004", "01005", "01006", "01007", "01008", "01015", "01011", "01012", "01014"],
            data.Subjects.Select(s => s.SubjectId));
        Assert.Equal(63, data.AssessmentCount);
        Assert.Equal(63, data.Subjects.Sum(s => s.AssessmentCount));
        Assert.Equal(75, data.Subjects.Sum(s => s.Points.Count));
        Assert.Equal(1, data.MinAssessments);
        Assert.Equal(20, data.MaxAssessments);
        Assert.Equal(0d, data.MinTimeDays, 6);
        Assert.Equal(1104d, data.MaxTimeDays, 6);
        Assert.Equal(-56.687898, data.MinPercentChange, 6);
        Assert.Equal(48.701299, data.MaxPercentChange, 6);
        Assert.Equal(-56.687898, data.MinBestPercentChange, 6);
        Assert.Equal(48.701299, data.MaxBestPercentChange, 6);
        Assert.Equal(4.648711, data.MedianBestPercentChange, 6);

        var subject = data.Subjects[0];
        Assert.Equal("01001", subject.SubjectId);
        Assert.Equal("RGT-419B-102-01001", subject.UniqueId);
        Assert.Equal("150 mg QD", subject.Group);
        Assert.Equal(0, subject.GroupIndex);
        Assert.Equal(15.7, subject.Baseline, 6);
        Assert.Equal(20, subject.AssessmentCount);
        Assert.Equal(21, subject.Points.Count);
        Assert.Equal(-56.687898, subject.BestPercentChange, 6);
        Assert.Equal("Tumor Assessment W104", subject.BestVisit);
        Assert.Equal(722d, subject.BestTimeDays, 6);
        Assert.Equal(ResponseCategory.PartialResponse, subject.Category);
        Assert.False(subject.CategoryFromResponse);
        Assert.Equal("PR", subject.ResponseCode);
        Assert.Equal("部分缓解", subject.ResponseLabel);

        var baseline = subject.Points[0];
        Assert.True(baseline.IsBaseline);
        Assert.Equal("基线", baseline.Visit);
        Assert.Equal(0d, baseline.TimeDays, 6);
        Assert.Equal(0d, baseline.PercentChange, 6);
        Assert.Equal(15.7, baseline.Value, 6);
        Assert.Equal(15.7, baseline.Baseline, 6);
        Assert.Equal(0d, baseline.Change, 6);
        Assert.Null(baseline.StudyDay);
        Assert.NotNull(baseline.Date);

        var first = subject.Points[1];
        Assert.False(first.IsBaseline);
        Assert.Equal("Tumor Assessment W8", first.Visit);
        Assert.Equal(50d, first.TimeDays, 6);
        Assert.Equal(1.910828, first.PercentChange, 6);
        Assert.Equal(16d, first.Value, 6);
        Assert.Equal(15.7, first.Baseline, 6);
        Assert.Equal(0.3, first.Change, 6);
        Assert.Equal(50d, first.StudyDay);
        Assert.NotNull(first.Date);
        Assert.Equal(subject.Points.Select(p => p.TimeDays).OrderBy(t => t), subject.Points.Select(p => p.TimeDays));

        var last = subject.Points[^1];
        Assert.Equal("Tumor Assessment W152 Unscheduled Visit 01", last.Visit);
        Assert.Equal(1104d, last.TimeDays, 6);
        Assert.Equal(-10.828025, last.PercentChange, 6);
        Assert.Equal(14d, last.Value, 6);

        var unscheduledOnly = data.Subjects.Single(s => s.SubjectId == "01006");
        Assert.Equal(1, unscheduledOnly.AssessmentCount);
        Assert.Equal(2, unscheduledOnly.Points.Count);
        Assert.Equal("Screening - Tumor Unscheduled Visit 01", unscheduledOnly.Points[1].Visit);
        Assert.Equal(14d, unscheduledOnly.Points[1].TimeDays, 6);
        Assert.Equal(36.099585, unscheduledOnly.Points[1].PercentChange, 6);
        Assert.Equal(36.099585, unscheduledOnly.BestPercentChange, 6);
        Assert.Equal(ResponseCategory.ProgressiveDisease, unscheduledOnly.Category);

        var swinging = data.Subjects.Single(s => s.SubjectId == "01014");
        Assert.Equal([-15.706806, -1.047120, 6.282723, 11.518325], swinging.Points.Skip(1).Select(p => Math.Round(p.PercentChange, 6)));
        Assert.Equal(-15.706806, swinging.BestPercentChange, 6);
        Assert.Equal("Tumor Assessment W8", swinging.BestVisit);
    }

    [Fact]
    public void Build_WithAdrs_UsesBestRespAndFallsBackForUnmatchedSubjects()
    {
        var data = SpiderBuilder.Build(Adtr(), new SpiderRequest("SUMDIAM"), Adrs()).Data!;

        Assert.True(data.HasResponseMapping);
        Assert.Equal("ADRS", data.ResponseDatasetName);
        Assert.Equal("BESTRESP", data.ResponseParameterCode);
        Assert.Equal(11, data.ResponseMatchedCount);
        Assert.Equal(1, data.ResponseDerivedCount);
        Assert.Equal(0, data.CountCategory(ResponseCategory.CompleteResponse));
        Assert.Equal(1, data.CountCategory(ResponseCategory.PartialResponse));
        Assert.Equal(6, data.CountCategory(ResponseCategory.StableDisease));
        Assert.Equal(5, data.CountCategory(ResponseCategory.ProgressiveDisease));

        var byId = data.Subjects.ToDictionary(s => s.SubjectId);
        Assert.Equal(ResponseCategory.PartialResponse, byId["01001"].Category);
        Assert.True(byId["01001"].CategoryFromResponse);

        // ADRS upgrades 01015 to PD even though its best percent change (+10.40%) would derive SD.
        Assert.Equal(10.396975, byId["01015"].BestPercentChange, 6);
        Assert.Equal(ResponseCategory.ProgressiveDisease, byId["01015"].Category);
        Assert.True(byId["01015"].CategoryFromResponse);
        Assert.Equal(ResponseCategory.StableDisease, byId["01007"].Category);
        Assert.True(byId["01007"].CategoryFromResponse);

        // 01006 has no BESTRESP record, so its category falls back to thresholds.
        Assert.Equal(ResponseCategory.ProgressiveDisease, byId["01006"].Category);
        Assert.False(byId["01006"].CategoryFromResponse);
    }

    [Fact]
    public void Build_GroupFilter_ReturnsOnlySelectedGroupWhileKeepingAllGroups()
    {
        var adtr = Adtr();
        var data = SpiderBuilder.Build(adtr, new SpiderRequest("SUMDIAM", "150 mg BID"), Adrs()).Data!;

        Assert.True(data.IsFiltered);
        Assert.Equal("150 mg BID", data.GroupFilter);
        Assert.Equal(["150 mg QD", "150 mg BID", "200 mg BID"], data.Groups);
        Assert.Equal(12, data.TotalSubjectCount);
        Assert.Equal(0, data.ExcludedCount);
        Assert.Equal(["01004", "01005", "01006", "01007", "01008", "01015"], data.Subjects.Select(s => s.SubjectId));
        Assert.All(data.Subjects, s => Assert.Equal("150 mg BID", s.Group));
        Assert.All(data.Subjects, s => Assert.Equal(1, s.GroupIndex));
        Assert.Equal(6, data.Subjects.Count);
        Assert.Equal(28, data.AssessmentCount);
        Assert.Equal(1, data.MinAssessments);
        Assert.Equal(18, data.MaxAssessments);
        Assert.Equal(1007d, data.MaxTimeDays, 6);
        Assert.Equal(6.973636, data.MedianBestPercentChange, 6);

        // Response counts are for the filtered subjects only: 5 matched + 1 derived (01006).
        Assert.Equal(5, data.ResponseMatchedCount);
        Assert.Equal(1, data.ResponseDerivedCount);
        Assert.Equal(0, data.CountCategory(ResponseCategory.PartialResponse));
        Assert.Equal(3, data.CountCategory(ResponseCategory.StableDisease));
        Assert.Equal(3, data.CountCategory(ResponseCategory.ProgressiveDisease));

        var last = SpiderBuilder.Build(adtr, new SpiderRequest("SUMDIAM", "200 mg BID"), Adrs()).Data!;
        Assert.Equal(["01011", "01012", "01014"], last.Subjects.Select(s => s.SubjectId));
        Assert.Equal(13, last.AssessmentCount);
        Assert.Equal(463d, last.MaxTimeDays, 6);
        Assert.Equal(3, last.ResponseMatchedCount);
        Assert.Equal(0, last.ResponseDerivedCount);
        Assert.Equal(3, last.CountCategory(ResponseCategory.StableDisease));

        var blank = SpiderBuilder.Build(adtr, new SpiderRequest("SUMDIAM", "  ")).Data!;
        Assert.False(blank.IsFiltered);
        Assert.Equal(12, blank.Subjects.Count);
    }

    [Fact]
    public void Build_InvalidRequests_FailWithUserFacingMessages()
    {
        var adtr = Adtr();

        var unknown = SpiderBuilder.Build(adtr, new SpiderRequest("XYZ"));
        Assert.False(unknown.IsSuccess);
        Assert.Contains("XYZ", unknown.Error);

        var blank = SpiderBuilder.Build(adtr, new SpiderRequest("  "));
        Assert.False(blank.IsSuccess);
        Assert.Contains("PARAMCD", blank.Error);

        var baselineOnly = SpiderBuilder.Build(adtr, new SpiderRequest("TUMSTATE"));
        Assert.False(baselineOnly.IsSuccess);
        Assert.Contains("TUMSTATE", baselineOnly.Error);
        Assert.Contains("基线后", baselineOnly.Error);

        var unknownGroup = SpiderBuilder.Build(adtr, new SpiderRequest("SUMDIAM", "999 mg"));
        Assert.False(unknownGroup.IsSuccess);
        Assert.Contains("999 mg", unknownGroup.Error);
        Assert.Contains("没有可评估", unknownGroup.Error);

        var noChangeSource = SpiderBuilder.Build(Adsl(), new SpiderRequest("SUMDIAM"));
        Assert.False(noChangeSource.IsSuccess);
        Assert.Contains("PARAMCD", noChangeSource.Error);
        Assert.Contains("BASE", noChangeSource.Error);
    }

    [Fact]
    public void DataFormatters_FormatPercentagesDaysAndMeasurements()
    {
        Assert.Equal("+48.70%", SpiderPlotData.FormatPercent(48.701));
        Assert.Equal("-56.69%", SpiderPlotData.FormatPercent(-56.688));
        Assert.Equal("-30%", SpiderPlotData.FormatTickPercent(-30d));
        Assert.Equal("0%", SpiderPlotData.FormatTickPercent(0d));
        Assert.Equal("50", SpiderPlotData.FormatDay(50d));
        Assert.Equal("0", SpiderPlotData.FormatDay(-0d));
        Assert.Equal("1104", SpiderPlotData.FormatDay(1104.04d));
        Assert.Equal("1104.2", SpiderPlotData.FormatDay(1104.2d));

        var data = SpiderBuilder.Build(Adtr(), new SpiderRequest("SUMDIAM")).Data!;
        Assert.Equal("15.7 mm", data.FormatValueWithUnit(15.7));
        Assert.Equal("-8.9 mm", data.FormatValueWithUnit(-8.9, signed: true));
        Assert.Equal("+7.5 mm", data.FormatValueWithUnit(7.5, signed: true));
    }
}
