namespace StatFigure.App.ViewModels;

/// <summary>Static description of one slot in the chart catalog.</summary>
public sealed record ChartSlotDescriptor(
    string Id,
    string Title,
    string EnglishTitle,
    string Subtitle,
    string Description,
    string Requirement,
    string IconData,
    bool IsAvailable,
    string AccentColor,
    string SoftColor,
    IReadOnlyList<string> Highlights);

/// <summary>
/// The chart catalog: available charts (pool plot, Kaplan-Meier curve, waterfall plot, spider plot, forest plot and box
/// plot) and reserved slots for future statistical charts. To add a chart: add a descriptor here with
/// <c>IsAvailable: true</c>, add its view model, view and a DataTemplate in App.axaml, then return the view model from
/// <see cref="MainWindowViewModel.SelectSlot"/>.
/// </summary>
public static class ChartCatalog
{
    public const string PoolPlotId = "pool";

    public const string KmPlotId = "km";

    public const string WaterfallPlotId = "waterfall";

    public const string SpiderPlotId = "spider";

    public const string ForestPlotId = "forest";

    public const string BoxPlotId = "box";

    public static readonly IReadOnlyList<ChartSlotDescriptor> Slots =
    [
        new(
            PoolPlotId,
            "泳池图",
            "Pool Plot",
            "ADTTE · 时间至事件分析",
            "按受试者展示时间至事件的持续时间，支持事件与删失标记、治疗组着色、参数切换与排序；可同时上传 ADRS 叠加缓解评估标记。",
            "ADTTE：USUBJID、PARAMCD、AVAL、CNSR（可选 TRTP、TRTA、EVNTDESC、STARTDT、ADT）；配对 ADRS：PARAMCD = OVRLRESP、AVALC、ADT / ADY",
            "M3 7 H18 M3 12 H14 M16.5 9.5 L19.5 12 L16.5 14.5 M3 17 H16",
            true,
            "#2563EB",
            "#EAF1FF",
            ["每个受试者一条泳道，按持续时间排序", "实心条形表示事件，浅色带箭头表示删失", "可多选 ADTTE + ADRS 自动识别并配对标记"]),
        new(
            KmPlotId,
            "Kaplan-Meier 曲线",
            "KM Curve",
            "ADTTE · 生存分析",
            "按治疗组绘制 Kaplan-Meier 生存曲线，含 95% 置信区间、删失刻度、中位生存期参考线、风险人数表与 Log-rank 检验。",
            "ADTTE：USUBJID、PARAMCD、AVAL、CNSR、TRTP",
            "M4 4 V20 H20 M4 6 H9 V9 H13 V12 H16 V15 H18 V18 H20",
            true,
            "#0D9488",
            "#E3F6F3",
            ["阶梯状生存曲线与删失刻度", "中位生存期参考线与 95% 置信区间", "风险人数表（Number at Risk）"]),
        new(
            WaterfallPlotId,
            "瀑布图",
            "Waterfall Plot",
            "ADTR · 肿瘤病灶评估",
            "按受试者展示靶病灶相对基线的最佳变化百分比，按变化幅度降序排列，区分缓解、疾病稳定与进展，并叠加 RECIST 阈值参考线；可配对 ADRS BESTRESP 判定缓解类别。",
            "ADTR：USUBJID、PARAMCD、AVAL、BASE、CHG / PCHG（如 SUMDIAM）；配对 ADRS：PARAMCD = BESTRESP、AVALC",
            "M3 13 H21 M6 13 V6 M10 13 V4 M14 13 V9 M18 13 V19",
            true,
            "#D97706",
            "#FEF3E2",
            ["按最佳变化百分比降序排列", "区分缓解、疾病稳定与进展", "可叠加 RECIST 阈值参考线"]),
        new(
            SpiderPlotId,
            "蜘蛛图",
            "Spider Plot",
            "ADTR · 纵向肿瘤变化",
            "按时间顺序连接每例受试者从基线起的肿瘤负荷变化轨迹，按最佳缓解状态着色，叠加 RECIST 阈值参考线，并支持按治疗组筛选与悬停高亮单例轨迹；可配对 ADRS BESTRESP 判定缓解类别。",
            "ADTR：USUBJID、PARAMCD、VISIT / AVISIT、AVAL、ADY（或 ADT）及 BASE / CHG / PCHG（如 SUMDIAM）；配对 ADRS：PARAMCD = BESTRESP、AVALC",
            "M4 4 V20 H20 M5 15 L9 11 L13 13 L17 8 L20 10 M5 17 L9 15 L13 16 L17 13 L20 15",
            true,
            "#7C3AED",
            "#F1EBFE",
            ["每条折线代表一例受试者的纵向变化轨迹", "按最佳缓解状态着色并叠加 RECIST 阈值", "支持按治疗组筛选与悬停突出显示"]),
        new(
            ForestPlotId,
            "森林图",
            "Forest Plot",
            "ADTTE · 亚组分析",
            "按治疗组比较 ADTTE 参数的 Peto 风险比与 95% 置信区间，展示总体及年龄、性别、种族、ECOG、临床分期、研究部分等亚组分层，并给出交互作用检验 P 值；可自动配对 ADSL 读取基线亚组变量。",
            "ADTTE：USUBJID、PARAMCD、数值型 AVAL、CNSR、TRTP；可选 ADSL：USUBJID、AGE、SEX、RACE、ECOGBL、分期、研究部分（STUPAR）",
            "M12 3 V21 M6 8 H18 M4 13 H20 M7 18 H17 M11 7 H13 V9 H11 Z M11 12 H13 V14 H11 Z M11 17 H13 V19 H11 Z",
            true,
            "#DB2777",
            "#FDEBF3",
            ["效应量点估计与置信区间", "无效线参考", "亚组分层与交互作用 P 值"]),
        new(
            BoxPlotId,
            "箱线图",
            "Box Plot",
            "BDS · 连续变量分布",
            "按治疗组展示连续型指标的箱体（Q1–Q3）、中位数、1.5 × IQR 须线与离群值，可叠加个体观测点与均值标记，支持仅基线记录与按 PARAMCD 切换指标。",
            "BDS / ADTR：USUBJID、PARAMCD、数值型 AVAL（可选 TRTP / TRTA、ABLFL）",
            "M8 8 H16 V16 H8 Z M8 11 H16 M12 4 V8 M12 16 V20 M3 12 H8 M16 12 H21",
            true,
            "#0284C7",
            "#E4F5FD",
            ["中位数、四分位距与须线", "叠加个体数据点", "支持按 PARAMCD 切换指标"]),
    ];
}
