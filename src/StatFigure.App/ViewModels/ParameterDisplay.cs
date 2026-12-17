namespace StatFigure.App.ViewModels;

/// <summary>Maps PARAMCD codes to short Chinese analysis names for chart titles.</summary>
internal static class ParameterDisplay
{
    public static string Name(string code, string parameterName)
    {
        var known = code.ToUpperInvariant() switch
        {
            "OS" => "总体生存期",
            "PFS" => "无进展生存期",
            "DOR" => "缓解持续时间",
            "DFS" => "无病生存期",
            "EFS" => "无事件生存期",
            "TTR" => "至缓解时间",
            "TTF" => "至治疗失败时间",
            "SUMDIAM" => "靶病灶直径之和",
            _ => null,
        };

        if (known is not null)
        {
            return known;
        }

        var cut = parameterName.IndexOf(" (", StringComparison.Ordinal);
        var shortName = cut > 0 ? parameterName[..cut] : parameterName;
        return string.IsNullOrWhiteSpace(shortName) ? code : shortName;
    }
}
