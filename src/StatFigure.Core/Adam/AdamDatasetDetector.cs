using StatFigure.Core.Xpt;

namespace StatFigure.Core.Adam;

/// <summary>Common ADaM dataset structures recognized by the application.</summary>
public enum AdamDatasetKind
{
    /// <summary>Time-to-event analysis dataset (ADTTE): USUBJID, PARAMCD, AVAL, CNSR.</summary>
    Adtte,

    /// <summary>Subject-level analysis dataset (ADSL).</summary>
    Adsl,

    /// <summary>Response analysis dataset (ADRS): PARAMCD with AVALC and ADT / ADY, including OVRLRESP.</summary>
    Adrs,

    /// <summary>Tumour assessment analysis dataset (ADTR): PARAMCD with AVAL and BASE / CHG / PCHG, including SUMDIAM.</summary>
    Adtr,

    /// <summary>Basic data structure (BDS): PARAMCD with AVAL / AVALC.</summary>
    Bds,

    /// <summary>Anything else (SDTM or unrecognized ADaM).</summary>
    Other,
}

/// <summary>Heuristic detector for the ADaM structure of an XPT member.</summary>
public static class AdamDatasetDetector
{
    /// <summary>Detects the ADaM structure from the member name and its variables.</summary>
    public static AdamDatasetKind Detect(XptTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        if (table.HasColumns("USUBJID", "PARAMCD", "AVAL", "CNSR"))
        {
            return AdamDatasetKind.Adtte;
        }

        if (table.HasColumns("USUBJID", "PARAMCD", "AVALC")
            && (table.FindColumn("ADT") is { IsNumeric: true } || table.FindColumn("ADY") is { IsNumeric: true })
            && (string.Equals(table.Name, "ADRS", StringComparison.OrdinalIgnoreCase) || HasParameterCode(table, "OVRLRESP")))
        {
            return AdamDatasetKind.Adrs;
        }

        if (table.HasColumns("USUBJID", "PARAMCD", "AVAL")
            && (table.FindColumn("PCHG") is { IsNumeric: true } || table.FindColumn("CHG") is { IsNumeric: true })
            && (string.Equals(table.Name, "ADTR", StringComparison.OrdinalIgnoreCase) || HasParameterCode(table, "SUMDIAM")))
        {
            return AdamDatasetKind.Adtr;
        }

        if (table.HasColumns("USUBJID", "PARAMCD", "AVAL") || table.HasColumns("USUBJID", "PARAMCD", "AVALC"))
        {
            return AdamDatasetKind.Bds;
        }

        if (table.HasColumns("USUBJID") && (table.HasColumns("TRT01P") || table.HasColumns("ARM") || table.HasColumns("ACTARM")))
        {
            return AdamDatasetKind.Adsl;
        }

        return AdamDatasetKind.Other;
    }

    /// <summary>Chinese display name of a dataset structure.</summary>
    public static string DisplayName(AdamDatasetKind kind) => kind switch
    {
        AdamDatasetKind.Adtte => "ADTTE · 时间至事件分析",
        AdamDatasetKind.Adsl => "ADSL · 受试者水平分析",
        AdamDatasetKind.Adrs => "ADRS · 肿瘤缓解评估",
        AdamDatasetKind.Adtr => "ADTR · 肿瘤病灶评估",
        AdamDatasetKind.Bds => "BDS · 基本数据结构的分析数据集",
        _ => "其他数据集",
    };

    /// <summary>Short badge text for a dataset structure.</summary>
    public static string ShortName(AdamDatasetKind kind) => kind switch
    {
        AdamDatasetKind.Adtte => "ADTTE",
        AdamDatasetKind.Adsl => "ADSL",
        AdamDatasetKind.Adrs => "ADRS",
        AdamDatasetKind.Adtr => "ADTR",
        AdamDatasetKind.Bds => "BDS",
        _ => "XPT",
    };

    private static bool HasParameterCode(XptTable table, string code)
    {
        var column = table.FindColumn("PARAMCD");
        if (column is null)
        {
            return false;
        }

        for (var row = 0; row < table.RowCount; row++)
        {
            if (string.Equals(column.GetString(row)?.Trim(), code, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
