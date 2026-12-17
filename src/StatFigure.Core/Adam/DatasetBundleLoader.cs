using StatFigure.Core.Charts.PoolPlot;
using StatFigure.Core.Charts.Waterfall;
using StatFigure.Core.Xpt;

namespace StatFigure.Core.Adam;

/// <summary>Role of one parsed file inside a loaded dataset bundle.</summary>
public enum DatasetRole
{
    /// <summary>Main dataset that drives the charts (normally ADTTE, or ADTR when no ADTTE is present).</summary>
    Primary,

    /// <summary>ADRS dataset paired with the primary dataset to supply OVRLRESP markers or BESTRESP responses.</summary>
    MarkerSource,

    /// <summary>ADTR dataset paired with an ADTTE primary to supply waterfall plot source data.</summary>
    WaterfallSource,

    /// <summary>ADSL dataset paired with an ADTTE primary to supply baseline subgroup variables for the forest plot.</summary>
    SubgroupSource,

    /// <summary>Any other parsed file that is kept visible but not used by the charts.</summary>
    Auxiliary,
}

/// <summary>One parsed XPT file in a dataset bundle.</summary>
public sealed record LoadedDatasetFile(string FilePath, XptTable Table, AdamDatasetKind Kind, DatasetRole Role)
{
    public string FileName => Path.GetFileName(FilePath);
}

/// <summary>A selected file that could not be read or parsed.</summary>
public sealed record SkippedDatasetFile(string FilePath, string Message)
{
    public string FileName => Path.GetFileName(FilePath);
}

/// <summary>Primary dataset plus all parsed files, the optional ADRS marker source and the optional ADTR waterfall source.</summary>
public sealed class DatasetBundle
{
    public required LoadedDatasetFile Primary { get; init; }

    public required IReadOnlyList<LoadedDatasetFile> Files { get; init; }

    public LoadedDatasetFile? MarkerSource { get; init; }

    public LoadedDatasetFile? WaterfallSource { get; init; }

    public LoadedDatasetFile? SubgroupSource { get; init; }

    public XptTable Table => Primary.Table;

    public AdamDatasetKind Kind => Primary.Kind;

    public XptTable? ResponseTable => MarkerSource?.Table;

    public XptTable? WaterfallTable => WaterfallSource?.Table;

    public XptTable? SubgroupTable => SubgroupSource?.Table;
}

/// <summary>Outcome of loading one or more XPT files; unreadable files are skipped instead of failing the whole load.</summary>
public sealed class DatasetLoadResult
{
    public DatasetBundle? Bundle { get; init; }

    public IReadOnlyList<SkippedDatasetFile> Skipped { get; init; } = [];
}

/// <summary>
/// Resolves a multi-file upload into one primary dataset, its optional ADRS response source, its optional ADTR
/// waterfall source and its optional ADSL subgroup source. Uploaded ADTTE wins as primary, then uploaded ADTR;
/// ADRS-only uploads pair with a sibling adtte*.xpt or adtr*.xpt, and ADTTE uploads fall back to a sibling adrs*.xpt,
/// adtr*.xpt or adsl*.xpt. Files that fail to parse are reported in <see cref="DatasetLoadResult.Skipped"/>.
/// </summary>
public static class DatasetBundleLoader
{
    public static DatasetLoadResult Load(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var parsed = new List<ParsedInput>();
        var skipped = new List<SkippedDatasetFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawPath in paths)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                continue;
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(rawPath);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                skipped.Add(new SkippedDatasetFile(rawPath, ex.Message));
                continue;
            }

            if (!seen.Add(fullPath))
            {
                continue;
            }

            if (!File.Exists(fullPath))
            {
                skipped.Add(new SkippedDatasetFile(fullPath, "文件不存在。"));
                continue;
            }

            try
            {
                var table = XptReader.Read(fullPath);
                parsed.Add(CreateInput(fullPath, table));
            }
            catch (Exception ex)
            {
                var message = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
                skipped.Add(new SkippedDatasetFile(fullPath, message));
            }
        }

        if (parsed.Count == 0)
        {
            return new DatasetLoadResult { Skipped = skipped };
        }

        ParsedInput? primary = parsed.FirstOrDefault(p => p.Kind == AdamDatasetKind.Adtte);
        ParsedInput? marker = null;
        ParsedInput? waterfall = null;
        ParsedInput? subgroup = null;

        if (primary is null)
        {
            var uploadedWaterfall = parsed.FirstOrDefault(p => p.IsWaterfall);
            if (uploadedWaterfall is not null)
            {
                primary = uploadedWaterfall;
                marker = parsed.FirstOrDefault(p => !ReferenceEquals(p, uploadedWaterfall) && p.IsResponse);
            }
            else
            {
                var uploadedResponse = parsed.FirstOrDefault(p => p.IsResponse);
                if (uploadedResponse is not null)
                {
                    var siblingTte = TryReadSibling(uploadedResponse.FilePath, "adtte");
                    if (siblingTte is { Kind: AdamDatasetKind.Adtte })
                    {
                        primary = siblingTte;
                        marker = uploadedResponse;
                    }
                    else
                    {
                        var siblingTr = TryReadSibling(uploadedResponse.FilePath, "adtr");
                        if (siblingTr is { IsWaterfall: true })
                        {
                            primary = siblingTr;
                            marker = uploadedResponse;
                        }
                    }
                }

                primary ??= parsed[0];
            }
        }

        if (primary.Kind == AdamDatasetKind.Adtte || primary.IsWaterfall)
        {
            marker ??= parsed.FirstOrDefault(p => !ReferenceEquals(p, primary) && p.IsResponse);
            if (marker is null)
            {
                var sibling = TryReadSibling(primary.FilePath, "adrs");
                if (sibling is { IsResponse: true })
                {
                    marker = sibling;
                }
            }
        }

        if (primary.IsWaterfall)
        {
            waterfall = primary;
        }
        else
        {
            waterfall = parsed.FirstOrDefault(p => !ReferenceEquals(p, primary) && p.IsWaterfall);
            if (waterfall is null && primary.Kind == AdamDatasetKind.Adtte)
            {
                var sibling = TryReadSibling(primary.FilePath, "adtr");
                if (sibling is { IsWaterfall: true })
                {
                    waterfall = sibling;
                }
            }
        }

        if (primary.Kind == AdamDatasetKind.Adtte)
        {
            subgroup = parsed.FirstOrDefault(p => !ReferenceEquals(p, primary) && p.Kind == AdamDatasetKind.Adsl);
            if (subgroup is null)
            {
                var sibling = TryReadSibling(primary.FilePath, "adsl");
                if (sibling is { Kind: AdamDatasetKind.Adsl })
                {
                    subgroup = sibling;
                }
            }
        }

        var files = new List<LoadedDatasetFile>();
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(ParsedInput input, DatasetRole role)
        {
            if (!added.Add(input.FilePath))
            {
                return;
            }

            files.Add(new LoadedDatasetFile(input.FilePath, input.Table, input.Kind, role));
        }

        Add(primary, DatasetRole.Primary);
        if (marker is not null)
        {
            Add(marker, DatasetRole.MarkerSource);
        }

        if (waterfall is not null && !ReferenceEquals(waterfall, primary))
        {
            Add(waterfall, DatasetRole.WaterfallSource);
        }

        if (subgroup is not null && !ReferenceEquals(subgroup, primary))
        {
            Add(subgroup, DatasetRole.SubgroupSource);
        }

        foreach (var input in parsed)
        {
            Add(input, DatasetRole.Auxiliary);
        }

        LoadedDatasetFile? waterfallSource = null;
        if (waterfall is not null)
        {
            waterfallSource = ReferenceEquals(waterfall, primary)
                ? files[0]
                : files.FirstOrDefault(f => f.Role == DatasetRole.WaterfallSource);
        }

        var bundle = new DatasetBundle
        {
            Primary = files[0],
            Files = files,
            MarkerSource = files.FirstOrDefault(f => f.Role == DatasetRole.MarkerSource),
            WaterfallSource = waterfallSource,
            SubgroupSource = files.FirstOrDefault(f => f.Role == DatasetRole.SubgroupSource),
        };

        return new DatasetLoadResult { Bundle = bundle, Skipped = skipped };
    }

    private static ParsedInput CreateInput(string filePath, XptTable table)
    {
        var kind = AdamDatasetDetector.Detect(table);
        var isResponse = kind != AdamDatasetKind.Adtte && PoolPlotBuilder.IsResponseDataset(table);
        var isWaterfall = WaterfallBuilder.CanBuild(table);
        return new ParsedInput(filePath, table, kind, isResponse, isWaterfall);
    }

    /// <summary>Finds a sibling XPT file in the same directory (prefers an exact name, then a matching prefix).</summary>
    private static string? FindSibling(string path, string stem)
    {
        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateFiles(directory)
                .Where(file => Path.GetExtension(file).Equals(".xpt", StringComparison.OrdinalIgnoreCase))
                .Where(file =>
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    return name.Equals(stem, StringComparison.OrdinalIgnoreCase)
                        || name.StartsWith(stem, StringComparison.OrdinalIgnoreCase);
                })
                .OrderBy(file => Path.GetFileNameWithoutExtension(file).Equals(stem, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(file => file.Length)
                .ThenBy(file => file, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Reads a sibling XPT file for automatic pairing; any failure simply means "not present".</summary>
    private static ParsedInput? TryReadSibling(string path, string stem)
    {
        var sibling = FindSibling(path, stem);
        if (sibling is null)
        {
            return null;
        }

        try
        {
            return CreateInput(sibling, XptReader.Read(sibling));
        }
        catch (Exception ex) when (ex is XptFormatException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    private sealed record ParsedInput(string FilePath, XptTable Table, AdamDatasetKind Kind, bool IsResponse, bool IsWaterfall);
}
