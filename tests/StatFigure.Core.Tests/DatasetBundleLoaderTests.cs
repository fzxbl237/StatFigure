using StatFigure.Core.Adam;
using StatFigure.Core.Charts.Forest;
using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Waterfall;
using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Core.Tests;

public sealed class DatasetBundleLoaderTests : IDisposable
{
    private readonly List<string> _directories = [];

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    [Fact]
    public void Load_AdtteAndAdrsFromSeparateDirectories_PairsUploadedMarkerSource()
    {
        var tteDir = CreateDirectory();
        var adrsDir = CreateDirectory();
        var tte = CopyAsset("adtte.xpt", tteDir, "adtte.xpt");
        var adrs = CopyAsset("adrs.xpt", adrsDir, "tumor_response.xpt");

        var result = DatasetBundleLoader.Load([tte, adrs]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(tte), bundle.Primary.FilePath);
        Assert.Equal(AdamDatasetKind.Adtte, bundle.Primary.Kind);
        Assert.Equal(DatasetRole.Primary, bundle.Primary.Role);
        var marker = Assert.IsType<LoadedDatasetFile>(bundle.MarkerSource);
        Assert.Equal(Path.GetFullPath(adrs), marker.FilePath);
        Assert.Equal(AdamDatasetKind.Adrs, marker.Kind);
        Assert.Equal(DatasetRole.MarkerSource, marker.Role);
        Assert.Equal([DatasetRole.Primary, DatasetRole.MarkerSource], bundle.Files.Select(f => f.Role));
        Assert.Same(marker.Table, bundle.ResponseTable);

        var data = PoolPlotBuilder.Build(bundle.Table, new PoolPlotRequest("OS"), bundle.ResponseTable).Data!;
        Assert.Equal(62, data.MarkerCount);
        Assert.Equal("ADRS", data.MarkerDatasetName);
    }

    [Fact]
    public void Load_AdtteOnly_UsesSiblingAdrs()
    {
        var directory = CreateDirectory();
        var tte = CopyAsset("adtte.xpt", directory, "adtte.xpt");
        var adrs = CopyAsset("adrs.xpt", directory, "adrs.xpt");

        var result = DatasetBundleLoader.Load([tte]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(tte), bundle.Primary.FilePath);
        var marker = Assert.IsType<LoadedDatasetFile>(bundle.MarkerSource);
        Assert.Equal(Path.GetFullPath(adrs), marker.FilePath);
        Assert.Equal(2, bundle.Files.Count);
        Assert.Equal([DatasetRole.Primary, DatasetRole.MarkerSource], bundle.Files.Select(f => f.Role));
    }

    [Fact]
    public void Load_AdtteOnly_WithoutSibling_HasNoMarkerSource()
    {
        var directory = CreateDirectory();
        var tte = CopyAsset("adtte.xpt", directory, "adtte.xpt");

        var result = DatasetBundleLoader.Load([tte]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(AdamDatasetKind.Adtte, bundle.Primary.Kind);
        Assert.Null(bundle.MarkerSource);
        Assert.Null(bundle.ResponseTable);
        var file = Assert.Single(bundle.Files);
        Assert.Equal(DatasetRole.Primary, file.Role);
    }

    [Fact]
    public void Load_AdrsOnly_PairsSiblingAdtteAsPrimary()
    {
        var directory = CreateDirectory();
        var siblingTte = CopyAsset("adtte.xpt", directory, "adtte_2024.xpt");
        var uploadedAdrs = CopyAsset("adrs.xpt", directory, "response_upload.xpt");

        var result = DatasetBundleLoader.Load([uploadedAdrs]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(siblingTte), bundle.Primary.FilePath);
        Assert.Equal(AdamDatasetKind.Adtte, bundle.Primary.Kind);
        Assert.Equal(DatasetRole.Primary, bundle.Primary.Role);
        var marker = Assert.IsType<LoadedDatasetFile>(bundle.MarkerSource);
        Assert.Equal(Path.GetFullPath(uploadedAdrs), marker.FilePath);
        Assert.Equal(DatasetRole.MarkerSource, marker.Role);
        Assert.Equal([DatasetRole.Primary, DatasetRole.MarkerSource], bundle.Files.Select(f => f.Role));
    }

    [Fact]
    public void Load_MixedSelection_AssignsPrimaryMarkerAndSubgroupRoles()
    {
        var directory = CreateDirectory();
        var adrs = CopyAsset("adrs.xpt", directory, "adrs.xpt");
        var adsl = CopyAsset("adsl.xpt", directory, "adsl.xpt");
        var tte = CopyAsset("adtte.xpt", directory, "adtte.xpt");

        var result = DatasetBundleLoader.Load([adrs, adsl, tte]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(tte), bundle.Primary.FilePath);
        Assert.Equal(Path.GetFullPath(adrs), bundle.MarkerSource!.FilePath);
        Assert.Equal(
            [DatasetRole.Primary, DatasetRole.MarkerSource, DatasetRole.SubgroupSource],
            bundle.Files.Select(f => f.Role));
        Assert.Equal(Path.GetFullPath(adsl), bundle.Files[2].FilePath);
        Assert.Equal(AdamDatasetKind.Adsl, bundle.Files[2].Kind);
        Assert.Equal(DatasetRole.SubgroupSource, bundle.Files[2].Role);
        Assert.Same(bundle.Files[2].Table, bundle.SubgroupTable);
    }

    [Fact]
    public void Load_AdtteUploadedWithAdslFromSeparateDirectory_PairsUploadedAdslAsSubgroupSource()
    {
        var tteDir = CreateDirectory();
        var adslDir = CreateDirectory();
        var tte = CopyAsset("adtte.xpt", tteDir, "adtte.xpt");
        var adsl = CopyAsset("adsl.xpt", adslDir, "baseline.xpt");

        var result = DatasetBundleLoader.Load([adsl, tte]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(tte), bundle.Primary.FilePath);
        Assert.Equal(Path.GetFullPath(adsl), bundle.SubgroupSource!.FilePath);
        Assert.Equal(DatasetRole.SubgroupSource, bundle.SubgroupSource.Role);
        Assert.Equal([DatasetRole.Primary, DatasetRole.SubgroupSource], bundle.Files.Select(f => f.Role));

        var data = ForestBuilder.Build(bundle.Table, new ForestRequest("OS", "150 mg BID", "150 mg QD"), bundle.SubgroupTable).Data!;
        Assert.Equal("ADSL", data.SubgroupDatasetName);
        Assert.Equal(2, data.DimensionCount);
    }

    [Fact]
    public void Load_AdtteOnly_PairsSiblingAdsl()
    {
        var directory = CreateDirectory();
        var tte = CopyAsset("adtte.xpt", directory, "adtte.xpt");
        var adsl = CopyAsset("adsl.xpt", directory, "adsl.xpt");

        var result = DatasetBundleLoader.Load([tte]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(tte), bundle.Primary.FilePath);
        Assert.Equal(Path.GetFullPath(adsl), bundle.SubgroupSource!.FilePath);
        Assert.Equal([DatasetRole.Primary, DatasetRole.SubgroupSource], bundle.Files.Select(f => f.Role));
        Assert.Null(bundle.MarkerSource);

        var data = ForestBuilder.Build(bundle.Table, new ForestRequest("OS", "150 mg BID", "150 mg QD"), bundle.SubgroupTable).Data!;
        Assert.Equal(["年龄", "研究部分"], data.Dimensions.Select(d => d.Title));
    }

    [Fact]
    public void Load_AdslOnly_IsPrimaryWithoutSubgroupSource()
    {
        var directory = CreateDirectory();
        var adsl = CopyAsset("adsl.xpt", directory, "adsl.xpt");

        var result = DatasetBundleLoader.Load([adsl]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(AdamDatasetKind.Adsl, bundle.Kind);
        Assert.Null(bundle.SubgroupSource);
        Assert.Null(bundle.SubgroupTable);
        Assert.Equal([DatasetRole.Primary], bundle.Files.Select(f => f.Role));
    }

    [Fact]
    public void Load_SkipsUnreadableAndMissingFilesButKeepsValidBundle()
    {
        var directory = CreateDirectory();
        var tte = CopyAsset("adtte.xpt", directory, "adtte.xpt");
        var invalid = Path.Combine(directory, "broken.xpt");
        File.WriteAllText(invalid, "this is not an xpt file");
        var missing = Path.Combine(directory, "missing.xpt");

        var result = DatasetBundleLoader.Load([invalid, tte, missing]);

        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(tte), bundle.Primary.FilePath);
        Assert.Null(bundle.MarkerSource);
        Assert.Equal([Path.GetFullPath(invalid), Path.GetFullPath(missing)], result.Skipped.Select(s => s.FilePath));
        Assert.Contains("XPORT", result.Skipped[0].Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("文件不存在。", result.Skipped[1].Message);
    }

    [Fact]
    public void Load_DuplicatePathsAreDeduplicated()
    {
        var directory = CreateDirectory();
        var tte = CopyAsset("adtte.xpt", directory, "adtte.xpt");

        var result = DatasetBundleLoader.Load([tte, tte, " ", tte.ToUpperInvariant()]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Single(bundle.Files);
        Assert.Equal(Path.GetFullPath(tte), bundle.Primary.FilePath);
    }

    [Fact]
    public void Load_WhenNothingParses_ReturnsNoBundleWithFailures()
    {
        var directory = CreateDirectory();
        var invalid = Path.Combine(directory, "broken.xpt");
        File.WriteAllText(invalid, "still not an xpt file");

        var result = DatasetBundleLoader.Load([invalid]);

        Assert.Null(result.Bundle);
        var skipped = Assert.Single(result.Skipped);
        Assert.Equal(Path.GetFullPath(invalid), skipped.FilePath);
        Assert.False(string.IsNullOrWhiteSpace(skipped.Message));
    }

    [Fact]
    public void Load_AdtrAndAdrs_UsesAdtrPrimaryAndPairsUploadedAdrsRegardlessOfOrder()
    {
        var adrsDir = CreateDirectory();
        var adtrDir = CreateDirectory();
        var adrs = CopyAsset("adrs.xpt", adrsDir, "response.xpt");
        var adtr = CopyAsset("adtr.xpt", adtrDir, "tumor.xpt");

        var result = DatasetBundleLoader.Load([adrs, adtr]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(adtr), bundle.Primary.FilePath);
        Assert.Equal(AdamDatasetKind.Adtr, bundle.Primary.Kind);
        Assert.Equal(DatasetRole.Primary, bundle.Primary.Role);
        var marker = Assert.IsType<LoadedDatasetFile>(bundle.MarkerSource);
        Assert.Equal(Path.GetFullPath(adrs), marker.FilePath);
        Assert.Equal(AdamDatasetKind.Adrs, marker.Kind);
        Assert.Equal(DatasetRole.MarkerSource, marker.Role);
        Assert.Same(bundle.Primary, bundle.WaterfallSource);
        Assert.Same(bundle.Primary.Table, bundle.WaterfallTable);
        Assert.Equal([DatasetRole.Primary, DatasetRole.MarkerSource], bundle.Files.Select(f => f.Role));

        var data = WaterfallBuilder.Build(bundle.WaterfallTable!, new WaterfallRequest("SUMDIAM"), bundle.ResponseTable).Data!;
        Assert.Equal(12, data.Subjects.Count);
        Assert.Equal(11, data.ResponseMatchedCount);
        Assert.Equal(1, data.CountCategory(ResponseCategory.PartialResponse));
        Assert.Equal(6, data.CountCategory(ResponseCategory.StableDisease));
        Assert.Equal(5, data.CountCategory(ResponseCategory.ProgressiveDisease));
    }

    [Fact]
    public void Load_AdtrAndAdrs_WithSiblingAdtte_KeepsUploadedAdtrPrimary()
    {
        var directory = CreateDirectory();
        var tte = CopyAsset("adtte.xpt", directory, "adtte.xpt");
        var adrs = CopyAsset("adrs.xpt", directory, "adrs.xpt");
        var adtr = CopyAsset("adtr.xpt", directory, "adtr.xpt");

        var result = DatasetBundleLoader.Load([adrs, adtr]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(adtr), bundle.Primary.FilePath);
        Assert.Equal(AdamDatasetKind.Adtr, bundle.Primary.Kind);
        Assert.Equal(Path.GetFullPath(adrs), bundle.MarkerSource!.FilePath);
        Assert.Same(bundle.Primary, bundle.WaterfallSource);
        Assert.Equal([DatasetRole.Primary, DatasetRole.MarkerSource], bundle.Files.Select(f => f.Role));
        Assert.DoesNotContain(bundle.Files, f => f.FilePath == Path.GetFullPath(tte));

        var full = DatasetBundleLoader.Load([adrs, adtr, tte]);
        var fullBundle = Assert.IsType<DatasetBundle>(full.Bundle);
        Assert.Equal(Path.GetFullPath(tte), fullBundle.Primary.FilePath);
        Assert.Equal(Path.GetFullPath(adtr), fullBundle.WaterfallSource!.FilePath);
    }

    [Fact]
    public void Load_AdtrOnly_PairsSiblingAdrs()
    {
        var directory = CreateDirectory();
        var adtr = CopyAsset("adtr.xpt", directory, "adtr.xpt");
        var adrs = CopyAsset("adrs.xpt", directory, "adrs.xpt");

        var result = DatasetBundleLoader.Load([adtr]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(adtr), bundle.Primary.FilePath);
        Assert.Equal(AdamDatasetKind.Adtr, bundle.Primary.Kind);
        var marker = Assert.IsType<LoadedDatasetFile>(bundle.MarkerSource);
        Assert.Equal(Path.GetFullPath(adrs), marker.FilePath);
        Assert.Equal([DatasetRole.Primary, DatasetRole.MarkerSource], bundle.Files.Select(f => f.Role));
        Assert.Same(bundle.Primary, bundle.WaterfallSource);
    }

    [Fact]
    public void Load_AdrsOnly_WithoutAdtte_PairsSiblingAdtrAsPrimary()
    {
        var directory = CreateDirectory();
        var siblingTr = CopyAsset("adtr.xpt", directory, "adtr_2024.xpt");
        var uploadedAdrs = CopyAsset("adrs.xpt", directory, "response_upload.xpt");

        var result = DatasetBundleLoader.Load([uploadedAdrs]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(siblingTr), bundle.Primary.FilePath);
        Assert.Equal(AdamDatasetKind.Adtr, bundle.Primary.Kind);
        var marker = Assert.IsType<LoadedDatasetFile>(bundle.MarkerSource);
        Assert.Equal(Path.GetFullPath(uploadedAdrs), marker.FilePath);
        Assert.Equal([DatasetRole.Primary, DatasetRole.MarkerSource], bundle.Files.Select(f => f.Role));
        Assert.Same(bundle.Primary, bundle.WaterfallSource);
    }

    [Fact]
    public void Load_AdtteAdtrAndAdrs_KeepsAdttePrimaryAndExposesWaterfallSource()
    {
        var directory = CreateDirectory();
        var adrs = CopyAsset("adrs.xpt", directory, "adrs.xpt");
        var adtr = CopyAsset("adtr.xpt", directory, "adtr.xpt");
        var tte = CopyAsset("adtte.xpt", directory, "adtte.xpt");

        var result = DatasetBundleLoader.Load([adrs, adtr, tte]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(tte), bundle.Primary.FilePath);
        Assert.Equal(AdamDatasetKind.Adtte, bundle.Primary.Kind);
        Assert.Equal(Path.GetFullPath(adrs), bundle.MarkerSource!.FilePath);
        var waterfall = Assert.IsType<LoadedDatasetFile>(bundle.WaterfallSource);
        Assert.Equal(Path.GetFullPath(adtr), waterfall.FilePath);
        Assert.Equal(AdamDatasetKind.Adtr, waterfall.Kind);
        Assert.Equal(DatasetRole.WaterfallSource, waterfall.Role);
        Assert.Same(waterfall.Table, bundle.WaterfallTable);
        Assert.Equal(
            [DatasetRole.Primary, DatasetRole.MarkerSource, DatasetRole.WaterfallSource],
            bundle.Files.Select(f => f.Role));

        var pool = PoolPlotBuilder.Build(bundle.Table, new PoolPlotRequest("OS"), bundle.ResponseTable).Data!;
        Assert.Equal(62, pool.MarkerCount);
        var waterfallData = WaterfallBuilder.Build(bundle.WaterfallTable!, new WaterfallRequest("SUMDIAM"), bundle.ResponseTable).Data!;
        Assert.Equal(11, waterfallData.ResponseMatchedCount);
    }

    [Fact]
    public void Load_AdtteOnly_PairsSiblingAdtr()
    {
        var directory = CreateDirectory();
        var tte = CopyAsset("adtte.xpt", directory, "adtte.xpt");
        var adtr = CopyAsset("adtr.xpt", directory, "adtr.xpt");

        var result = DatasetBundleLoader.Load([tte]);

        Assert.Empty(result.Skipped);
        var bundle = Assert.IsType<DatasetBundle>(result.Bundle);
        Assert.Equal(Path.GetFullPath(tte), bundle.Primary.FilePath);
        Assert.Null(bundle.MarkerSource);
        var waterfall = Assert.IsType<LoadedDatasetFile>(bundle.WaterfallSource);
        Assert.Equal(Path.GetFullPath(adtr), waterfall.FilePath);
        Assert.Equal(DatasetRole.WaterfallSource, waterfall.Role);
        Assert.Equal([DatasetRole.Primary, DatasetRole.WaterfallSource], bundle.Files.Select(f => f.Role));

        var data = WaterfallBuilder.Build(bundle.WaterfallTable!, new WaterfallRequest("SUMDIAM"), bundle.ResponseTable).Data!;
        Assert.Equal(12, data.Subjects.Count);
        Assert.Equal(0, data.ResponseMatchedCount);
    }

    private string CreateDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "StatFigureTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _directories.Add(directory);
        return directory;
    }

    private static string CopyAsset(string assetName, string targetDirectory, string targetName)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Assets", assetName);
        var target = Path.Combine(targetDirectory, targetName);
        File.Copy(source, target);
        return target;
    }
}
