using StatFigure.Core.Adam;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Core.Tests;

public class PoolPlotBuilderTests
{
    private static XptTable Adtte() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtte.xpt"));

    private static XptTable Adrs() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adrs.xpt"));

    [Fact]
    public void ListParameters_ListsCodesWithCounts()
    {
        var options = PoolPlotBuilder.ListParameters(Adtte());

        Assert.Equal(["PFS", "DOR", "OS"], options.Select(o => o.Code));
        Assert.Equal(11, options.Single(o => o.Code == "OS").Count);
        Assert.Equal("Overall Survival (months)", options.Single(o => o.Code == "OS").Name);
    }

    [Fact]
    public void Build_Os_ProducesSortedSwimmerLanes()
    {
        var result = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("OS"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("ADTTE", data.DatasetName);
        Assert.Equal("OS", data.ParameterCode);
        Assert.Equal("Overall Survival (months)", data.ParameterName);
        Assert.Equal("个月", data.TimeUnit);
        Assert.Equal("TRTP", data.GroupVariable);
        Assert.Equal(11, data.Subjects.Count);
        Assert.Equal(6, data.EventCount);
        Assert.Equal(5, data.CensoredCount);
        Assert.Equal(0, data.ExcludedCount);

        // Sorted by duration, longest first.
        var durations = data.Subjects.Select(s => s.Duration).ToArray();
        Assert.Equal(durations.OrderByDescending(d => d), durations);
        Assert.Equal("01001", data.Subjects[0].SubjectId);
        Assert.Equal(37.026694, data.Subjects[0].Duration, 6);
        Assert.True(data.Subjects[0].IsCensored);
        Assert.Equal("No Event of Interest Occurred", data.Subjects[0].EventDescription);
        Assert.Equal("2023-04-28", data.Subjects[0].StartDate);
        Assert.Equal("2026-05-28", data.Subjects[0].EndDate);

        Assert.Equal("01011", data.Subjects[^1].SubjectId);
        Assert.Equal(1.905544, data.MinDuration, 6);
        Assert.Equal(37.026694, data.MaxDuration, 6);
        Assert.Equal(20.073922, data.MedianDuration, 6);
    }

    [Fact]
    public void Build_Os_GroupsFollowTreatmentNumberOrder()
    {
        var data = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("OS")).Data!;

        Assert.Equal(["150 mg QD", "150 mg BID", "200 mg BID"], data.Groups.Select(g => g.Name));
        Assert.Equal([3, 5, 3], data.Groups.Select(g => g.Count));
        Assert.Equal([0, 1, 2], data.Groups.Select(g => g.ColorIndex));
        Assert.All(data.Subjects, s => Assert.Equal(s.Group, data.Groups[s.GroupIndex].Name));
    }

    [Fact]
    public void Build_AscendingAndGroupedOrders()
    {
        var table = Adtte();

        var ascending = PoolPlotBuilder.Build(table, new PoolPlotRequest("OS", PoolPlotSortOrder.DurationAscending)).Data!;
        Assert.Equal("01011", ascending.Subjects[0].SubjectId);
        Assert.Equal("01001", ascending.Subjects[^1].SubjectId);

        var grouped = PoolPlotBuilder.Build(table, new PoolPlotRequest("OS", PoolPlotSortOrder.GroupThenDuration)).Data!;
        var groups = grouped.Subjects.Select(s => s.GroupIndex).ToArray();
        Assert.Equal(groups.OrderBy(g => g), groups);
        foreach (var group in grouped.Groups)
        {
            var durations = grouped.Subjects.Where(s => s.GroupIndex == group.ColorIndex).Select(s => s.Duration).ToArray();
            Assert.Equal(durations.OrderByDescending(d => d), durations);
        }
    }

    [Fact]
    public void Build_DorWithSingleRecord_Works()
    {
        var data = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("DOR")).Data!;
        Assert.Single(data.Subjects);
        Assert.Equal("32.821355", data.MedianDuration.ToString("0.000000"));
    }

    [Fact]
    public void Build_UnknownParameter_FailsWithMessage()
    {
        var result = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("XYZ"));
        Assert.False(result.IsSuccess);
        Assert.Contains("XYZ", result.Error);
    }

    [Fact]
    public void Build_NonAdtteDataset_FailsWithMissingColumns()
    {
        var adsl = XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adsl.xpt"));
        Assert.False(PoolPlotBuilder.CanBuild(adsl));
        Assert.Equal(AdamDatasetKind.Adsl, AdamDatasetDetector.Detect(adsl));

        var result = PoolPlotBuilder.Build(adsl, new PoolPlotRequest("OS"));
        Assert.False(result.IsSuccess);
        Assert.Contains("PARAMCD", result.Error);
    }

    [Fact]
    public void CanProvideMarkers_AndIsResponseDataset_DetectAdrs()
    {
        var adrs = Adrs();
        Assert.True(PoolPlotBuilder.CanProvideMarkers(adrs));
        Assert.True(PoolPlotBuilder.IsResponseDataset(adrs));
        Assert.Equal(AdamDatasetKind.Adrs, AdamDatasetDetector.Detect(adrs));
        Assert.Equal("ADRS", AdamDatasetDetector.ShortName(AdamDatasetKind.Adrs));
        Assert.False(PoolPlotBuilder.CanProvideMarkers(null));
        Assert.False(PoolPlotBuilder.IsResponseDataset(Adtte()));
        Assert.False(PoolPlotBuilder.IsResponseDataset(XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adsl.xpt"))));
    }

    [Fact]
    public void Build_WithoutAdrs_HasNoMarkers()
    {
        var data = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("OS")).Data!;

        Assert.False(data.HasMarkers);
        Assert.Equal(0, data.MarkerCount);
        Assert.Null(data.MarkerDatasetName);
        Assert.Empty(data.MarkerCategories);
        Assert.All(data.Subjects, s => Assert.Empty(s.Markers));
    }

    [Fact]
    public void Build_OsWithAdrs_OverlaysOvrlrespMarkers()
    {
        var result = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("OS"), Adrs());

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.True(data.HasMarkers);
        Assert.Equal("ADRS", data.MarkerDatasetName);
        Assert.Equal("OVRLRESP", data.MarkerParameterCode);
        Assert.Equal(62, data.MarkerCount);
        Assert.Equal(
            [ResponseCategory.PartialResponse, ResponseCategory.StableDisease, ResponseCategory.ProgressiveDisease],
            data.MarkerCategories);
        Assert.Equal(18, data.CountMarkers(ResponseCategory.PartialResponse));
        Assert.Equal(36, data.CountMarkers(ResponseCategory.StableDisease));
        Assert.Equal(8, data.CountMarkers(ResponseCategory.ProgressiveDisease));

        var subject = data.Subjects.Single(s => s.SubjectId == "01001");
        Assert.Equal(20, subject.Markers.Count);
        var first = subject.Markers[0];
        Assert.Equal("SD", first.Code);
        Assert.Equal(ResponseCategory.StableDisease, first.Category);
        Assert.Equal("疾病稳定", first.Label);
        Assert.Equal(50d / PoolPlotBuilder.DaysPerMonth, first.Time, 6);
        Assert.Equal("2023-06-16", first.Date);
        Assert.Equal("Tumor Assessment W8", first.Visit);

        var last = subject.Markers[^1];
        Assert.Equal("PD", last.Code);
        Assert.Equal(ResponseCategory.ProgressiveDisease, last.Category);
        Assert.Equal(36.271047, last.Time, 5);
        Assert.Equal("2026-05-05", last.Date);
        Assert.Equal("Tumor Assessment W152 Unscheduled Visit 01", last.Visit);
        Assert.All(subject.Markers, m => Assert.InRange(m.Time, 0d, subject.Duration));
        for (var i = 1; i < subject.Markers.Count; i++)
        {
            Assert.True(subject.Markers[i - 1].Time <= subject.Markers[i].Time);
        }

        // 01006 only exists in ADRS, its OVRLRESP record must not create a lane or leak into the counts.
        Assert.DoesNotContain(data.Subjects, s => s.SubjectId == "01006");
        Assert.All(data.Subjects, s => Assert.All(s.Markers, m => Assert.InRange(m.Time, 0d, s.Duration)));
    }

    [Fact]
    public void Build_PfsWithAdrs_AlignsLastPdWithTheEventBarEnd()
    {
        var data = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("PFS"), Adrs()).Data!;

        var subject = data.Subjects.Single(s => s.SubjectId == "01001");
        Assert.Equal(20, subject.Markers.Count);
        var last = subject.Markers[^1];
        Assert.Equal("PD", last.Code);
        Assert.Equal(subject.Duration, last.Time, 5);

        // 01005 has SD at day 51 and 113, both inside its 3.71-month PFS bar.
        var early = data.Subjects.Single(s => s.SubjectId == "01005");
        Assert.Equal(2, early.Markers.Count);
        Assert.All(early.Markers, m => Assert.InRange(m.Time, 0d, early.Duration + 1e-6));

        // 01007's PD at day 275 (9.03 months) coincides with its PFS event at 9.03 months.
        var progressor = data.Subjects.Single(s => s.SubjectId == "01007");
        Assert.Equal(5, progressor.Markers.Count);
        var pd = progressor.Markers[^1];
        Assert.Equal("PD", pd.Code);
        Assert.Equal(progressor.Duration, pd.Time, 5);
    }

    [Fact]
    public void Build_DorWithAdrs_MeasuresMarkersFromTheResponseStart()
    {
        var data = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("DOR"), Adrs()).Data!;

        var subject = Assert.Single(data.Subjects);
        // The SD at ADY 50 happened before the first PR (2023-08-11) and lies outside the DOR bar.
        Assert.Equal(19, subject.Markers.Count);
        var first = subject.Markers[0];
        Assert.Equal("PR", first.Code);
        Assert.Equal(1d / PoolPlotBuilder.DaysPerMonth, first.Time, 6);
        var last = subject.Markers[^1];
        Assert.Equal("PD", last.Code);
        Assert.Equal(subject.Duration, last.Time, 5);
    }

    [Fact]
    public void Build_WithNonResponseTable_IgnoresMarkers()
    {
        var adsl = XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adsl.xpt"));

        var result = PoolPlotBuilder.Build(Adtte(), new PoolPlotRequest("OS"), adsl);

        Assert.True(result.IsSuccess, result.Error);
        Assert.False(result.Data!.HasMarkers);
        Assert.All(result.Data.Subjects, s => Assert.Empty(s.Markers));
    }
}
