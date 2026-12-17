using StatFigure.Core.Charts.Km;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Core.Tests;

public class KmBuilderTests
{
    private static XptTable Adtte() => XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adtte.xpt"));

    [Fact]
    public void Build_Os_ProducesOneCurvePerTreatmentGroup()
    {
        var result = KmBuilder.Build(Adtte(), new KmRequest("OS"));

        Assert.True(result.IsSuccess, result.Error);
        var data = result.Data!;
        Assert.Equal("ADTTE", data.DatasetName);
        Assert.Equal("OS", data.ParameterCode);
        Assert.Equal("Overall Survival (months)", data.ParameterName);
        Assert.Equal("个月", data.TimeUnit);
        Assert.Equal("TRTP", data.GroupVariable);
        Assert.Equal(6, data.EventCount);
        Assert.Equal(5, data.CensoredCount);
        Assert.Equal(0, data.ExcludedCount);

        Assert.Equal(["150 mg QD", "150 mg BID", "200 mg BID"], data.Groups.Select(g => g.Name));
        Assert.Equal([3, 5, 3], data.Groups.Select(g => g.SubjectCount));
        Assert.Equal([2, 2, 2], data.Groups.Select(g => g.EventCount));
        Assert.Equal([1, 3, 1], data.Groups.Select(g => g.CensoredCount));
        Assert.Equal([0, 1, 2], data.Groups.Select(g => g.ColorIndex));
    }

    [Fact]
    public void Build_Os_KaplanMeierStepsAndConfidenceIntervals()
    {
        var data = KmBuilder.Build(Adtte(), new KmRequest("OS")).Data!;

        var qd = data.Groups[0];
        Assert.Equal(3, qd.Points.Count);
        AssertStep(qd.Points[0], 0d, 1d, 1d, 1d);
        AssertStep(qd.Points[1], 5.059548, 0.666667, 0.054073, 0.945206);
        AssertStep(qd.Points[2], 11.367556, 0.333333, 0.008962, 0.774149);
        AssertClose(11.367556, qd.MedianSurvival!.Value);
        var qdCensor = Assert.Single(qd.CensorMarks);
        AssertClose(37.026694, qdCensor.Time);
        AssertClose(1d / 3d, qdCensor.Survival);

        var bid = data.Groups[1];
        Assert.Equal(3, bid.Points.Count);
        AssertStep(bid.Points[1], 16.295688, 0.75, 0.127947, 0.960549);
        AssertStep(bid.Points[2], 31.474333, 0.375, 0.010971, 0.808001);
        AssertClose(31.474333, bid.MedianSurvival!.Value);
        Assert.Equal(3, bid.CensorMarks.Count);
        AssertClose(4.895277, bid.CensorMarks[0].Time);
        AssertClose(1d, bid.CensorMarks[0].Survival);
        AssertClose(20.073922, bid.CensorMarks[1].Time);
        AssertClose(0.75d, bid.CensorMarks[1].Survival);
        AssertClose(35.055441, bid.CensorMarks[2].Time);
        AssertClose(0.375d, bid.CensorMarks[2].Survival);

        var high = data.Groups[2];
        Assert.Equal(3, high.Points.Count);
        AssertStep(high.Points[1], 22.242300, 0.5, 0.005983, 0.910410);
        AssertStep(high.Points[2], 23.523614, 0d, 0d, 0d);
        AssertClose(22.242300, high.MedianSurvival!.Value);
        AssertClose(1.905544, Assert.Single(high.CensorMarks).Time);

        // Point lookup follows the step function.
        AssertClose(1d, qd.SurvivalAt(0d));
        AssertClose(2d / 3d, qd.SurvivalAt(6d));
        AssertClose(1d / 3d, qd.SurvivalAt(100d));
        Assert.Null(qd.PointAt(-1d));
    }

    [Fact]
    public void Build_Os_ConfidenceIntervalsStayOrdered()
    {
        var data = KmBuilder.Build(Adtte(), new KmRequest("OS")).Data!;

        foreach (var group in data.Groups)
        {
            foreach (var point in group.Points)
            {
                Assert.InRange(point.Lower, 0d, 1d);
                Assert.InRange(point.Upper, 0d, 1d);
                Assert.True(point.Lower <= point.Survival + 1e-12, $"{group.Name}: lower > survival at t={point.Time}");
                Assert.True(point.Survival <= point.Upper + 1e-12, $"{group.Name}: survival > upper at t={point.Time}");
            }
        }
    }

    [Fact]
    public void Build_MedianConfidenceIntervals()
    {
        var os = KmBuilder.Build(Adtte(), new KmRequest("OS")).Data!;

        // 150 mg QD: median 11.37; lower bound reached at 5.06 (pointwise lower 0.054), upper never below 0.5.
        AssertClose(5.059548, os.Groups[0].MedianCiLower!.Value);
        Assert.Null(os.Groups[0].MedianCiUpper);

        // 150 mg BID: median 31.47; lower bound reached at 16.30, upper never below 0.5.
        AssertClose(16.295688, os.Groups[1].MedianCiLower!.Value);
        Assert.Null(os.Groups[1].MedianCiUpper);

        // 200 mg BID: median 22.24; lower bound 22.24, upper bound 23.52 (upper CI hits 0 there).
        AssertClose(22.242300, os.Groups[2].MedianCiLower!.Value);
        AssertClose(23.523614, os.Groups[2].MedianCiUpper!.Value);

        Assert.Contains("未达到", os.FormatMedianCi(os.Groups[0]));
        Assert.Contains("–", os.FormatMedianCi(os.Groups[0]));
        Assert.DoesNotContain("未达到", os.FormatMedianCi(os.Groups[2]));

        var dor = KmBuilder.Build(Adtte(), new KmRequest("DOR")).Data!;
        AssertClose(32.821355, dor.Groups[0].MedianCiLower!.Value);
        AssertClose(32.821355, dor.Groups[0].MedianCiUpper!.Value);
    }

    [Fact]
    public void Build_Os_RiskTableTicksAndCounts()
    {
        var data = KmBuilder.Build(Adtte(), new KmRequest("OS")).Data!;

        Assert.Equal([0d, 5d, 10d, 15d, 20d, 25d, 30d, 35d, 40d], data.RiskTimes);
        Assert.Equal(40d, data.RiskTimes[^1]);
        Assert.Equal([3, 3, 2, 1, 1, 1, 1, 1, 0], data.Groups[0].AtRisk);
        Assert.Equal([5, 4, 4, 4, 3, 2, 2, 1, 0], data.Groups[1].AtRisk);
        Assert.Equal([3, 2, 2, 2, 2, 0, 0, 0, 0], data.Groups[2].AtRisk);
    }

    [Fact]
    public void Build_Os_LogRankTest()
    {
        var data = KmBuilder.Build(Adtte(), new KmRequest("OS")).Data!;

        Assert.Equal(2, data.LogRankDegreesOfFreedom);
        Assert.NotNull(data.LogRankChiSquare);
        Assert.NotNull(data.LogRankPValue);
        AssertClose(0.818310, data.LogRankChiSquare!.Value, 1e-4);
        AssertClose(0.664211, data.LogRankPValue!.Value, 1e-4);
    }

    [Fact]
    public void Build_Pfs_HasDifferentCurvesAndLogRank()
    {
        var data = KmBuilder.Build(Adtte(), new KmRequest("PFS")).Data!;

        Assert.Equal(3, data.Groups.Count);
        AssertClose(1.774127, data.Groups[0].MedianSurvival!.Value);
        AssertClose(9.034908, data.Groups[1].MedianSurvival!.Value);
        AssertClose(7.227926, data.Groups[2].MedianSurvival!.Value);
        AssertClose(0.053898, data.LogRankChiSquare!.Value, 1e-4);
        AssertClose(0.973411, data.LogRankPValue!.Value, 1e-4);
        Assert.Equal(2, data.LogRankDegreesOfFreedom);
    }

    [Fact]
    public void Build_DorWithSingleSubject_SkipsLogRank()
    {
        var data = KmBuilder.Build(Adtte(), new KmRequest("DOR")).Data!;

        var group = Assert.Single(data.Groups);
        Assert.Equal(1, group.SubjectCount);
        AssertClose(32.821355, group.MedianSurvival!.Value);
        Assert.Equal(0d, group.Points[^1].Survival);
        Assert.Null(data.LogRankChiSquare);
        Assert.Null(data.LogRankPValue);
        Assert.Equal(0, data.LogRankDegreesOfFreedom);
        Assert.Equal([1, 1, 1, 1, 1, 1, 1, 0, 0], group.AtRisk);
    }

    [Fact]
    public void Build_UnknownParameter_FailsWithMessage()
    {
        var result = KmBuilder.Build(Adtte(), new KmRequest("XYZ"));

        Assert.False(result.IsSuccess);
        Assert.Contains("XYZ", result.Error);
    }

    [Fact]
    public void Build_NonAdtteDataset_FailsWithMissingColumns()
    {
        var adsl = XptReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "adsl.xpt"));
        Assert.False(KmBuilder.CanBuild(adsl));

        var result = KmBuilder.Build(adsl, new KmRequest("OS"));
        Assert.False(result.IsSuccess);
        Assert.Contains("PARAMCD", result.Error);
        Assert.Contains("AVAL", result.Error);
    }

    [Fact]
    public void ChiSquarePValue_MatchesKnownQuantiles()
    {
        // df = 2: P(X > x) = exp(-x / 2).
        AssertClose(Math.Exp(-0.5), KmBuilder.ChiSquarePValue(1d, 2));
        AssertClose(0.664211, KmBuilder.ChiSquarePValue(0.818310, 2), 1e-4);

        // df = 1: P(X > 3.8414588) = 0.05 and P(X > 6.6348966) = 0.01.
        AssertClose(0.05, KmBuilder.ChiSquarePValue(3.8414588, 1), 1e-5);
        AssertClose(0.01, KmBuilder.ChiSquarePValue(6.6348966, 1), 1e-5);
        Assert.Equal(1d, KmBuilder.ChiSquarePValue(0d, 2));
    }

    private static void AssertClose(double expected, double actual, double tolerance = 1e-5)
    {
        Assert.True(
            Math.Abs(expected - actual) <= tolerance,
            $"Expected {expected} (±{tolerance}) but got {actual}.");
    }

    private static void AssertStep(KmStepPoint point, double time, double survival, double lower, double upper)
    {
        AssertClose(time, point.Time);
        AssertClose(survival, point.Survival);
        AssertClose(lower, point.Lower);
        AssertClose(upper, point.Upper);
    }
}
