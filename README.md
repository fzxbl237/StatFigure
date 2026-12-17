# StatFigure · 临床统计图表工作台

基于 **Avalonia 12 + .NET 10** 的桌面应用（界面控件采用 **TKCode.Arc** 控件库）：选择、拖入或命令行传入一个或多个 SAS XPORT（`.xpt`）文件后自动解析 ADaM 数据集，识别主数据集（ADTTE / ADTR）与配对数据集（ADRS / ADSL）并生成、展示统计图表——目前包含**泳池图（Pool Plot / Swimmer Plot）**、**Kaplan-Meier 生存曲线**、**瀑布图（Waterfall Plot）**、**蜘蛛图（Spider Plot）**、**森林图（Forest Plot）**与**箱线图（Box Plot）**。例如：`adtte` 中 `PARAMCD = "OS"` 的受试者持续时间泳池图与分组生存曲线（可叠加 `adrs` 中 `PARAMCD = "OVRLRESP"` 的肿瘤缓解评估标记）；`adtr` 中 `PARAMCD = "SUMDIAM"` 的靶病灶直径之和瀑布图与按治疗组着色的纵向变化蜘蛛图（可配对 `adrs` 中 `PARAMCD = "BESTRESP"` 的最佳总体缓解类别）；`adtte` + `adsl` 的 Peto 风险比森林图（总体及年龄、性别、种族、ECOG、临床分期、研究部分等亚组分层与交互作用检验）；以及按治疗组展示连续型指标分布（Q1–Q3、中位数、1.5 × IQR 须线、离群值、个体观测点与均值）的箱线图（BDS / ADTR / ADTTE 均可）。可在一次上传中同时选择 `adtte.xpt`、`adtr.xpt`、`adsl.xpt` 与 `adrs.xpt`（不限目录），或只选其中一个由应用自动查找同目录的配对文件。

图表渲染参考了 `TKCode.Arc.AdvancedCharts` 的思路：全部自绘（`Control.Render`）、统一的调色板/设计令牌、悬停高亮、浮层提示、入场动画与空状态插画，不依赖第三方图表库。

---

## 快速开始

环境要求：.NET SDK 10.x（Windows / Linux / macOS 均可，桌面窗口需要图形环境）。

```bash
# 运行（空状态：点击“上传 XPT 文件”或把 .xpt 拖进窗口；支持一次多选/多拖）
dotnet run --project src/StatFigure.App

# 启动时直接打开某个 XPT 文件，或同时传入多个文件（ADTTE / ADTR + ADRS / ADSL，可来自不同目录）
dotnet run --project src/StatFigure.App -- "C:\Users\zhi\Desktop\Regor\adam\adtte.xpt"
dotnet run --project src/StatFigure.App -- "C:\data\adtte.xpt" "C:\data\adrs.xpt"
dotnet run --project src/StatFigure.App -- "C:\data\adtte.xpt" "C:\data\adsl.xpt" "C:\data\adrs.xpt"
dotnet run --project src/StatFigure.App -- "C:\data\adtr.xpt" "C:\data\adrs.xpt"

# 运行 Core 数据层测试（108 个）与 Charts 导出测试（58 个）
dotnet test tests/StatFigure.Core.Tests
dotnet test tests/StatFigure.Charts.Tests

# 构建整个解决方案
dotnet build StatFigure.sln
```

> 建议优先用 `adtte.xpt` 体验：加载后默认显示 OS 泳池图，点击侧栏 **Kaplan-Meier 曲线** 即可查看同参数的生存曲线；若同时选择了（或同目录存在）`adsl.xpt`，侧栏 **森林图** 会从 ADSL 读取基线亚组变量，默认展示 OS 的 Peto 风险比（试验组默认取显示顺序最后的治疗组、参照组默认取首个治疗组；样本数据中默认的 `200 mg BID vs 150 mg QD` 两组受试者恰好同属一个亚组分类，因此只显示“总体”行，把试验组切换为 `150 mg BID` 即可看到“年龄”和“研究部分”两个亚组维度及交互作用检验）。若选择了 `adtr.xpt`，侧栏 **瀑布图** 会显示 `SUMDIAM` 靶病灶变化并自动选中，点击 **蜘蛛图** 可查看同一参数的纵向肿瘤变化轨迹。**箱线图** 对 BDS / ADTR / ADTTE 等任意含 `USUBJID`、`PARAMCD` 与数值型 `AVAL` 的数据集可用：主数据集为 ADTTE 时可在箱线图中查看 OS / PFS / DOR 分布，主数据集为 ADTR 时默认展示 SUMDIAM（存在 `ABLFL` 时可切换“仅基线”）。上传时可一次多选（或拖入/命令行传入多个）`adtte.xpt`、`adtr.xpt`、`adsl.xpt` 与 `adrs.xpt`，应用会自动识别：已选 ADTTE 时以 ADTTE 为主数据集，未选 ADTTE 而选了 ADTR 时以 ADTR 为主数据集，ADRS 配对为标记来源（`OVRLRESP` 标记 / `BESTRESP` 缓解类别），另一个肿瘤数据集作为瀑布/蜘蛛来源，ADSL 配对为亚组来源（森林图基线亚组变量）（文件可以在不同目录）；只传其中一个时，仍会自动查找同目录的 `adrs*.xpt` / `adtr*.xpt` / `adsl*.xpt` / `adtte*.xpt` 作为兜底。侧栏“已加载数据集”会列出所有已解析文件及其角色（主数据集 / 标记来源 / 瀑布来源 / 亚组来源 / 已加载），顶部徽标显示 `+ ADRS 标记`。用 `adsl.xpt` 或其它不满足条件的数据集打开时，各图表都会给出“暂不支持”的说明与缺失变量。加载完成后的默认视图：主数据集为 ADTTE 时选中泳池图；主数据集为 ADTR 时选中瀑布图；否则若箱线图可用则选中箱线图，再否则回到泳池图。

---

## 功能一览

| 能力 | 说明 |
| --- | --- |
| XPT 解析 | 自实现 SAS XPORT V5/V8 读取器：80 字节记录头、NAMESTR（140/216）、IBM System/360 浮点、SAS 缺失值（`.`、`._`、`.A`–`.Z`）、80 字节对齐补齐、`DATE/DATETIME/TIME` 等格式转 ISO 文本 |
| 数据集识别 | 自动判定 `ADTTE` / `ADTR` / `ADSL` / `ADRS` / `BDS` / `Other`，并显示行数、列数、文件大小、解析耗时；支持一次选择多个文件，自动选出主数据集（优先 ADTTE，其次 ADTR）、ADRS 作为标记/缓解来源、ADTR 作为瀑布来源、ADSL 作为森林图亚组来源（优先所选文件，缺失时查找同目录 `adrs*.xpt` / `adtr*.xpt` / `adsl*.xpt` 兜底）并展示每个文件的角色；无法解析的文件会被跳过并提示，不影响其余文件加载 |
| 治疗组解析 / 分组变量 | 默认优先取 `TRTP`，依次回退 `TRTA/ARM/ACTARM/TRT01P/TRT01A`，并按 `TRTPN` 等序号变量排序（泳池图、KM、瀑布图、蜘蛛图、森林图与箱线图共用）；侧栏“分组变量”下拉可指定任意分类列（其他字符列或取值较少的数值列，如 `SEX`、`AGE`、`RACE`，数值列按显示文本分组；`USUBJID`/`SUBJID`/`STUDYID`/`SITEID` 与常量列自动排除），切换后所有图表的标题、副标题、图例、分组统计、页脚与导出元数据同步反映实际分组变量；森林图仍要求至少两个分组 |
| 人群筛选（Excel 式） | 侧栏“人群筛选”卡片按列添加条件：选择任意列（主数据集列优先，并包含 ADSL / ADTR / ADRS 中的额外列）→ 选择条件 → 设置取值，支持字符列“属于所选值（可多选，带取值与行数计数）/ 不属于所选值 / 包含 / 不包含 / 等于 / 不等于 / 为空 / 非空”与数值列“介于（含边界）/ 等于 / 不等于 / 大于 / 大于等于 / 小于 / 小于等于 / 为空 / 非空”；条件以标签形式列出并可单个移除或“清除全部”，多个条件为 AND 关系；条件按首个包含该列的数据集（主数据集优先）求值，命中受试者的 `USUBJID` 集合再过滤所有关联数据集（ADSL 亚组、ADRS 缓解、ADTR 瀑布来源），因此六个图表、KPI、侧栏插槽徽标与 SVG/HTML/PPTX 导出都基于同一筛选人群重算；筛选摘要显示“命中 X / Y 例受试者 · M / N 行”，未命中任何受试者时给出提示；图表页脚与导出数据源追加“已筛选：…”条件描述 |
| 泳池图 | 每例受试者一条泳道；事件为实心圆角条，删失为浅色带箭头条；按治疗组着色；图例含 `n=` 计数；横轴自适应刻度；支持参数切换、三种排序、数值标签开关 |
| 缓解评估标记（OVRLRESP） | 读取 ADRS（需 `USUBJID`、`PARAMCD`、`AVALC` 及 `ADT` 或 `ADY`）：多选/拖入时直接配对所选 ADRS，或自动查找同目录 `adrs*.xpt`；筛选 `PARAMCD = "OVRLRESP"`，按 `USUBJID` 叠加到受试者条形上：CR 绿色圆点、PR 绿色菱形、SD 灰色方块、PD 红色三角、其他灰色小圆点；标记按 `(ADT − ADTTE.STARTDT + 1)` 换算到当前参数的时间单位，仅绘制落在条形范围内的评估；图例显示各类别数量（如 `PR 18`），随排序/参数切换自动重算；无 ADRS 时静默降级为普通泳池图 |
| 泳池图交互 | 悬停高亮当前行并压暗其余行、浮层提示（受试者编号、组别、持续时间、事件描述、起止日期；有标记时追加“缓解评估”计数摘要与“最近评估”）；悬停单个标记放大并显示评估卡片（响应类别、受试者、评估时间、评估日期、评估访视）；入场逐行错开动画。导出的 HTML / SVG 在浏览器中同样支持上述悬停效果；导出的 PowerPoint 演示文稿在放映时可通过点击行触发行高亮、其余行压暗、标签切换与详情卡片（见“图表导出”） |
| Kaplan-Meier 数据 | 按 `PARAMCD` 与治疗组计算 KM 阶梯曲线、Greenwood 对数-对数 95% 置信区间、删失时间点、中位生存期及其 95% 置信区间（Brookmeyer–Crowley）、风险人数表与整体 Log-rank 检验（χ² 与 P 值） |
| Kaplan-Meier 视图 | 多组阶梯曲线与 95% CI 带、删失 `+` 标记、50% 参考线与各组中位生存期标注（如 `mOS 11.37`）、共享刻度的风险人数表、图例；支持 95% 置信区间与风险人数表开关 |
| Kaplan-Meier 交互 | 悬停曲线显示十字准线与各曲线交点，浮层提示当前时间下每组的生存率、风险人数与 95% CI；**悬停中位生存期标记（圆点或 `mOS` 标签）弹出中位值及 95% CI 卡片**；曲线自左向右揭示动画 |
| 瀑布图数据 | 读取 ADTR（需 `USUBJID`、`PARAMCD`、`AVAL` 及 `PCHG` / `CHG` / `BASE` 之一，如 `SUMDIAM`）：按受试者取基线后最佳（最小）变化百分比，按变化降序排列；治疗组取值与泳池图/KM 共用；可配对 ADRS `PARAMCD = "BESTRESP"` 的 `AVALC`（CR / PR / SD / PD）作为条形缓解类别，缺失时按 RECIST 阈值推断（≤ −30% 为 PR、≥ +20% 为 PD、其余为 SD）；支持多参数列表（仅列出可生成瀑布图的参数） |
| 瀑布图视图 | 每个受试者一根自 0% 基线向上/向下生长的圆角柱（颜色区分 CR / PR / SD / PD / NE）、数值标签（默认 ±x.x%）、受试者编号、% 纵轴与刻度、旋转纵轴标题；顶部图例显示各类别例数与 `RECIST 阈值 -30% / +20%` 虚线键，图内绘制 −30% 与 +20% 虚线及右侧 `-30%` / `+20%` 胶囊标注；支持“RECIST 阈值”和“数值标签”开关；柱宽随例数自适应，标签自动避让 |
| 瀑布图交互 | 悬停柱体：高亮当前列背景并压暗其余柱、当前受试者编号与数值标签加粗；浮层提示显示受试者（SUBJID / USUBJID）、治疗组、最佳变化百分比、最佳评估值、基线值、绝对变化（带单位，如 mm）、评估访视、评估日期与天数、评估次数、缓解依据（`ADRS · BESTRESP` 或 `RECIST 阈值推断`）；柱体自 0% 基线错开生长动画 |
| 蜘蛛图数据 | 读取 ADTR（需 `USUBJID`、`PARAMCD`、`VISIT` / `AVISIT`、`AVAL`、`ADY`（或 `ADT`）及 `BASE` / `CHG` / `PCHG` 之一，如 `SUMDIAM`）：每例受试者保留基线点（`ABLFL = "Y"` 或等价基线，归一化到第 0 天）及全部基线后评估，按研究日升序连成纵向变化轨迹；变化百分比优先 `PCHG`，其次 `CHG / BASE`、`(AVAL − BASE) / BASE`、`CHG / (AVAL − CHG)`；每例最佳变化取所有基线后评估中的最小值；缓解类别优先取配对 ADRS `PARAMCD = "BESTRESP"` 的 `AVALC`（CR / PR / SD / PD），缺失时按 RECIST 阈值推断（≤ −30% 为 PR、≥ +20% 为 PD、其余为 SD）；支持多参数列表与按治疗组筛选（全部治疗组或单一组），筛选后坐标轴按所选组重新自适应 |
| 蜘蛛图视图 | 每例受试者一条折线（从基线 0% 起按评估时间连接各节点），按最佳缓解类别着色（CR / PR / SD / PD / NE），折线与节点同色并带白色描边，基线处有统一起点标记；顶部图例显示各类别例数与 `RECIST 阈值 -30% / +20%` 虚线键，图内绘制 −30% 与 +20% 虚线及右侧胶囊标注；横轴为研究日（天）自适应刻度，纵轴为相对基线变化（%）；支持“分析参数”“治疗组”切换与“RECIST 阈值”开关；折线自左向右揭示并随例错开动画 |
| 蜘蛛图交互 | 悬停折线或任意节点（悬停两节点之间的线段时自动吸附到较近端点）：当前受试者轨迹高亮加粗并放大节点，其余折线压暗，同时显示贯穿绘图区的纵向虚线与浮层提示卡；提示卡展示受试者（SUBJID / USUBJID）、治疗组、评估访视（长名称自动换行）、评估日期与天数、百分比变化、当前评估值、基线值、绝对变化（带单位，如 mm）、最佳变化与最佳访视、评估次数、缓解依据（`ADRS · BESTRESP` 或 `RECIST 阈值推断`）；节点就近命中（约 11px）优先于线段命中（约 7px） |
| 森林图数据 | 读取 ADTTE（需 `USUBJID`、`PARAMCD`、数值型 `AVAL`、数值型 `CNSR` 及治疗组变量），按试验组 vs 参照组计算 Peto 单步法风险比（log HR = (O − E) / V）、95% 置信区间与 Log-rank P 值；亚组维度依次为年龄（`AGE`：`<65 岁` / `≥65 岁`）、性别（`SEX`：女性 / 男性）、种族（`RACE` 映射为常见类别）、ECOG 评分（`ECOGBL` 或 `ECOG`）、临床分期（`MHCLSTA` / `CLINSTG` / `STAGE`）、研究部分（`STUPAR`）；亚组变量优先读取配对的 ADSL（按 `USUBJID` 关联），缺失时回退到 ADTTE 自身；仅保留至少两个非空分类的维度；每个维度以逆方差加权 χ² 检验（k − 1 自由度）给出交互作用 P 值；支持多参数列表（需至少两个治疗组）、试验组 / 参照组切换与同组校验 |
| 森林图视图 | 三线表风格：列头（亚组 / 试验组 事件/例数 / 参照组 事件/例数 / HR (95% CI)）、总体菱形（亚组方块大小按 1/SE² 加权）与置信区间须线、各维度标题行（右侧标注“交互作用 P = …”）、亚组效应方块与须线、不可估计行以 `NE` 文本显示；对数刻度横轴与自适应刻度（0.005–50 量级）、`HR = 1` 无效参考线与刻度标签；底部坐标轴标题“风险比（试验组 vs 参照组，对数刻度）”；支持“交互作用 P”显示开关；无亚组数据时仅展示总体行 |
| 森林图交互 | 悬停任意数据行高亮整行并显示浮层卡片：亚组名称与所属维度标签、治疗组对比、试验组 / 参照组事件数 / 例数及百分比、合计事件/例数、风险比（95% CI）、对数 HR（SE）、Log-rank P、交互作用 P（仅有亚组时）；卡片按行位置自动避让 |
| 箱线图数据 | 读取 BDS / ADTR / ADTTE 等含 `USUBJID`、`PARAMCD` 与数值型 `AVAL` 的数据集（如 `SUMDIAM`、OS / PFS / DOR）：按治疗组（`TRTP` 优先，回退 `TRTA/ARM/…`，无治疗组变量时合并为“全部受试者”单组）计算每组 Q1 / 中位数 / Q3（线性插值，R type 7 分位数）、1.5 × IQR 须线（端点为围栏内最远的实际观测值）、离群值与均值，以及合并样本的四分位数；存在 `ABLFL` 时可切换“仅基线”（只保留 `ABLFL = "Y"` 的记录）；支持多参数列表与按 `PARAMCD` 切换；缺失 / 非数值 `AVAL` 记录计入跳过数 |
| 箱线图视图 | 按治疗组绘制竖向箱体（圆角矩形 Q1–Q3）、中位线、须线与端帽、离群值空心圆点；可叠加个体观测点（确定性抖动）与白色均值圆点；横轴为组别标签与 `n = 例数`（观察数多于受试者数时显示 `n = 观察数 · M 例`），纵轴自适应刻度与旋转轴标题（`PARAM` 自带单位时自动追加“（单位）”，如 `Sum of Diameter (mm)`）；支持“数据点”“均值”与“仅基线”开关；单组数据同样可绘制 |
| 箱线图交互 | 悬停某一治疗组：高亮该组背景列并压暗其余组，浮层卡片显示观察记录数、受试者数、中位数（Q2）、Q1–Q3、四分位距（IQR）、范围、须线范围、均值与离群值（带单位，如 `1 个：33.08 months`） |
| KPI 卡片 | 泳池图：受试者数、事件数、删失数、中位持续时间；KM：受试者数、事件数、删失数、Log-rank P 值（附 χ² 与自由度）及每组摘要（n / 事件 / 删失 / 中位生存期与 95% CI）；瀑布图：受试者数、缓解（CR + PR，附 CR / PR 例数）、疾病控制（CR + PR + SD，附疾病控制率）、中位最佳变化（附范围）及各类别 chip；蜘蛛图：受试者数（筛选时附全部例数）、最长随访（附基线后评估点总数与每例评估次数范围）、缓解（CR + PR，附 CR / PR 例数）、中位最佳变化（附范围）及各类别 chip；森林图：受试者数（附试验组 / 参照组例数）、事件数（附两组事件数）、风险比 HR（附 95% CI，不可估计显示 `NE`）、Log-rank P（附“Peto 单步法 · N 个亚组维度”或“总体比较”）及分组 / 维度 chip（亚组数 · 交互作用 P）；箱线图：受试者数（附分组方式与组数）、观察记录（附每组中位条数）、离群值（超出 1.5 × IQR 须线）、合并中位数（附单位与 Q1–Q3）及各治疗组 chip（条数 · 例数） |
| 图表导出 | 泳池图、KM、瀑布图、蜘蛛图、森林图与箱线图视图工具栏的“导出”菜单支持 **SVG 矢量图**（独立文件：标题、KPI 卡、图表本体与页脚）、**HTML 报告**（自包含单文件：内联 SVG 图表 + KPI 卡 + 分组/类别摘要 + 响应式/打印样式）与 **PowerPoint 演示文稿（.pptx）**（单页原生可编辑形状 + 文本框）；**泳池图导出内嵌预渲染的悬停态与轻量脚本，在浏览器中打开即可获得与界面一致的悬停高亮/压暗、标签加粗、标记放大与详情卡片**；**泳池图 PPTX 保留动态交互**：放映时逐行擦除入场，点击任意一行触发行高亮带淡入、其余行压暗至 42%、标签/数值切换、条末端旁淡入受试者明细卡片，点击卡片或另一行即可切换/关闭（高亮带、明细卡片与悬停态标签初始停放在幻灯片下方，编辑视图与放映初始画面均保持干净，点击后滑入到位）；KM、瀑布图、蜘蛛图、森林图与箱线图导出为静态原生形状；屏幕与导出共用同一套 `IChartSurface` 渲染代码，导出时禁用入场动画 |
| 输入方式 | 文件选择对话框（支持多选）、多文件拖拽到窗口、命令行多个参数；侧栏列出已加载数据集与角色（主数据集 / 标记来源 / 瀑布来源 / 亚组来源 / 已加载），标题栏右侧的数据集 chip 显示当前主数据集（文件名、类型徽标、行列规模与 `+ ADRS 标记` 配对标识）并提供“上传 XPT 文件”入口；解析失败或部分文件被跳过时顶部错误横幅可关闭 |
| 可扩展插槽 | 泳池图、Kaplan-Meier 曲线、瀑布图、蜘蛛图、森林图与箱线图六个插槽均已接入；侧栏按 `ChartCatalog` 自动列出，未接入的新插槽以 `PlannedChartViewModel` 展示规划说明与所需数据集 |

---

## 解决方案结构

```
StatFigure.sln
├─ src/
│  ├─ StatFigure.Core/                 纯数据层（无 UI 依赖）
│  │  ├─ Xpt/                          XPT 读取与人群筛选：XptReader、IbmFloat、XptTable/Column/Variable（SelectRows 子集）、CohortFilter（条件/操作符、按 USUBJID 对齐多表求值）、CohortColumns（筛选列、分组变量候选、取值计数与数值范围）
│  │  ├─ Adam/                         AdamDatasetDetector（数据集类型判定：ADTTE / ADTR / ADSL / ADRS / BDS / Other）、DatasetBundleLoader（多文件解析、主数据集与 ADRS / ADTR / ADSL 来源配对、同目录兜底）
│  │  └─ Charts/
│  │     ├─ AdtteSupport.cs            共用约定：治疗组/指定分组列解析（支持数值列显示文本）、组排序、时间单位推断
│  │     ├─ PoolPlot/                  PoolPlotBuilder（数据构建 + OVRLRESP 标记叠加）、PoolPlotModels
│  │     ├─ Km/                        KmBuilder（KM 估计、CI、中位、风险表、Log-rank）、KmModels
│  │     ├─ Waterfall/                 WaterfallBuilder（最佳 PCHG、分组、BESTRESP 缓解类别）、WaterfallModels
│  │     ├─ Spider/                    SpiderBuilder（纵向轨迹、基线归一化、分组筛选、BESTRESP 缓解类别）、SpiderModels
│  │     ├─ Forest/                    ForestBuilder（Peto 风险比、95% CI、亚组分层、交互作用检验）、ForestModels
│  │     └─ Box/                       BoxBuilder（四分位数、1.5 × IQR 须线、离群值、仅基线筛选）、BoxModels
│  ├─ StatFigure.Charts/               Avalonia 自绘图表控件库
│  │  ├─ PoolChart.cs / .Render.cs / .Tooltip.cs / .Interactive.cs / .Export.cs     泳池图控件（渲染 / 提示卡 / 交互导出 / 导出）
│  │  ├─ KmChart.cs / .Render.cs / .Tooltip.cs / .Export.cs       Kaplan-Meier 控件（渲染 / 悬停提示 / 导出）
│  │  ├─ WaterfallChart.cs / .Render.cs / .Tooltip.cs / .Export.cs  瀑布图控件（渲染 / 悬停提示 / 导出）
│  │  ├─ SpiderChart.cs / .Render.cs / .Tooltip.cs / .Export.cs     蜘蛛图控件（渲染 / 悬停提示 / 导出）
│  │  ├─ ForestChart.cs / .Render.cs / .Tooltip.cs / .Export.cs     森林图控件（渲染 / 悬停提示 / 导出）
│  │  ├─ BoxChart.cs / .Render.cs / .Tooltip.cs / .Export.cs        箱线图控件（渲染 / 悬停提示 / 导出）
│  │  ├─ Rendering/                    渲染抽象层：ChartSurface（IChartSurface、IInteractiveSurface、AvaloniaChartSurface、ChartText、ChartPath）、SvgChartSurface（SVG 后端）、PptxSurface / PptxExporter（PPTX 原生形状记录与 OOXML 打包、触发器动画）、ChartExporter（SVG/HTML/PPTX 报告组装）
│  │  └─ PoolChartDefaults.cs          调色板与各类画刷（各图表共用）
│  └─ StatFigure.App/                  桌面应用（MVVM + Fluent 主题 + TKCode.Arc 控件）
│     ├─ Program.cs / App.axaml        应用入口、字体回退（Inter + Microsoft YaHei UI）、TKCode.Arc 注册（UseArc + 浅色主题 + 品牌强调色）、DataTemplate 映射
│     ├─ Views/MainWindow.axaml        主窗口基于 `arc:ArcWindow`，仅保留一行 Arc 自绘标题栏（应用图标 + “临床统计图表工作台”标题 + 右侧数据集状态 chip 与“上传 XPT 文件”按钮 + 最小化/最大化/关闭按钮，支持拖动、双击最大化/还原与 Windows Aero Snap）；窗口标题与界面文案均不含项目名，导出失败提示弹窗同为 `ArcWindow`
│     ├─ Services/ChartExportService.cs 导出保存对话框（SVG / HTML / PPTX）与文件写入
│     ├─ Styles/                       Tokens.axaml（颜色令牌）、Icons.axaml（矢量图标）、Controls.axaml（控件样式，含 Arc Button 的 .link / .dropzone / .slot 自定义模板与 .toggle-pill 开关胶囊）
│     ├─ Converters/                   ToggleTextConverter（布尔 → 显示/隐藏、仅基线/全部 文案）
│     ├─ ViewModels/                   MainWindowViewModel、CohortViewModel（人群筛选条件与分组变量状态）、PoolPlotViewModel、KmChartViewModel、WaterfallChartViewModel、SpiderChartViewModel、ForestChartViewModel、BoxChartViewModel、ChartCatalog、SelectText …（各图表 ViewModel 的 UpdateCohort 在筛选/分组变化时替换数据表并重建，保留当前参数、排序、开关、治疗组筛选与森林图两组选择）
│     └─ Views/                        MainWindow、PoolPlotView、KmChartView、WaterfallChartView、SpiderChartView、ForestChartView、BoxChartView、PlannedChartView
└─ tests/
   ├─ StatFigure.Core.Tests/           xunit 测试：IbmFloat、XptReader、PoolPlotBuilder、KmBuilder、WaterfallBuilder、SpiderBuilder、ForestBuilder、BoxBuilder、DatasetBundleLoader、CohortFilter / CohortColumns、GroupVariableTests（108 个；Assets 内含 adtte.xpt / adsl.xpt / adrs.xpt / adtr.xpt）
   └─ StatFigure.Charts.Tests/         Avalonia.Headless + Skia 测试：SVG 序列化、HTML 报告结构、交互层、PPTX 打包与触发器动画、真实数据导出（58 个）
```

数据流：

```
.xpt 文件（可多个）→ DatasetBundleLoader.Load → XptReader.Read × N → AdamDatasetDetector.Detect（识别 ADTTE / ADTR / ADRS / ADSL / …）
        → 选出主数据集（已选优先 ADTTE，其次 ADTR；仅选 ADRS 时查找同目录 adtte.xpt 或 adtr.xpt）并配对 ADRS 来源、ADTR 瀑布来源（优先所选文件，缺失时查找同目录 adrs.xpt / adtr.xpt）与 ADSL 亚组来源（仅 ADTTE 主数据集；优先所选 ADSL，缺失时查找同目录 adsl.xpt），不可读文件记为 Skipped
        → MainWindowViewModel.LoadFilesAsync（后台线程解析并计时，更新侧栏已加载数据集与角色、按数据集类型标记插槽就绪状态）
        ├─ PoolPlotViewModel(table, kind, responseTable)               → PoolPlotBuilder.Build(request, responseTable) → PoolPlotData    → PoolChart.Data
        ├─ KmChartViewModel(table, kind)                               → KmBuilder.Build(request)                     → KmPlotData     → KmChart.Data
        ├─ WaterfallChartViewModel(waterfallTable, waterfallKind, responseTable) → WaterfallBuilder.Build(request, responseTable) → WaterfallPlotData → WaterfallChart.Data
        ├─ SpiderChartViewModel(waterfallTable, waterfallKind, responseTable)    → SpiderBuilder.Build(request, responseTable)    → SpiderPlotData    → SpiderChart.Data
        ├─ ForestChartViewModel(table, kind, subgroupTable)            → ForestBuilder.Build(request, subgroupTable)  → ForestPlotData → ForestChart.Data
        └─ BoxChartViewModel(table, kind)                              → BoxBuilder.Build(request)                    → BoxPlotData    → BoxChart.Data
        → 侧栏插槽按 ChartCatalog.Id 选择当前视图模型，由 App.axaml 的 DataTemplate 渲染对应视图；加载后默认选中泳池图（ADTTE 主数据集）、瀑布图（ADTR 主数据集）或箱线图（其余支持箱线图的数据集）
        → 侧栏“人群筛选 / 分组变量”变化（CohortViewModel.CohortChanged）
        → MainWindowViewModel.ApplyCohort → CohortFilter.Apply([primary, waterfall, response, subgroup])（按 USUBJID 对齐）→ 各 ViewModel.UpdateCohort(过滤后表, groupVariable, filterDescription) 重建数据并刷新插槽徽标
```

---

## 如何新增一个统计图（插槽化扩展）

泳池图、Kaplan-Meier 曲线、瀑布图、蜘蛛图、森林图与箱线图就是按这套插槽机制接入的，新增其它图表（例如火山图、Ridgeline 图）只需五步，不需要改动已有图表：

1. **Core 数据构建**：在 `StatFigure.Core/Charts/<Chart>/` 下新增构建器与模型，输入 `XptTable`、输出只读的绘图数据（治疗组列等公共约定直接调用 `AdtteSupport`）。
2. **图表控件**：在 `StatFigure.Charts/` 下新增 `Control`（参考 `PoolChart` / `KmChart` / `WaterfallChart` / `SpiderChart` / `ForestChart` / `BoxChart` 的 `Render`、悬停、提示分层与 `IChartSurface` 导出写法），颜色从 `PoolChartDefaults` 获取。
3. **View + ViewModel**：新增 `Views/<Chart>View.axaml(.cs)` 与 `ViewModels/<Chart>ViewModel.cs`（用 `[ObservableProperty]` / `[RelayCommand]`，标题短名可复用 `ParameterDisplay.Name`，导出信息通过 `BuildExportInfo()` 提供）。
4. **注册模板**：在 `App.axaml` 的 `Application.DataTemplates` 中加入 `<Chart>ViewModel → <Chart>View` 的映射。
5. **接入插槽**：把 `ChartCatalog.cs` 中对应描述的 `IsAvailable` 改为 `true` 并新增 `<Chart>PlotId`，在 `MainWindowViewModel` 的 `LoadFilesAsync` 中创建视图模型、`SelectSlot` 中返回它，并在加载后对该插槽调用 `MarkReady(...)`；未接入的预留插槽（`IsAvailable: false`）由 `PlannedChartViewModel` 展示规划说明与所需数据集。

---

## 人群筛选与分组变量

侧栏在“数据源”卡片下方提供两个全局设置（加载数据集后可见），作用于全部六个图表与所有导出格式：

- **人群筛选（Excel 式）**
  - 选择“列”（主数据集全部列优先，随后是 ADSL / ADTR / ADRS 中不重名的额外列，例如 ADTTE 不含 `SEX`/`AGE` 时可直接选 ADSL 的列），再选择“条件”并设置取值：
    - 字符列：`属于所选值（可多选）`、`不属于所选值`（复选框列出全部不同取值与行数，可“全选 / 清空”）、`包含`、`不包含`、`等于`、`不等于`、`为空（缺失）`、`非空`；
    - 数值列：`介于（含边界）`、`等于`、`不等于`、`大于`、`大于等于`、`小于`、`小于等于`、`为空（缺失）`、`非空`（提示文字显示该列数据范围，边界可反序输入）。
  - 点击“添加筛选条件”把条件加入活动列表（以标签显示，例如 `TRTP 属于 150 mg BID`、`AGE 介于 40 – 65`，标签右侧 `×` 可移除单个条件，“清除全部”一键还原）；多个条件为 AND 关系。字符比较不区分大小写，空白值只匹配“为空”。
  - **按受试者对齐**：每条条件在首个包含该列的数据集中求值（主数据集优先），得到命中受试者的 `USUBJID` 集合（无 `USUBJID` 的表退化为行号过滤）；随后所有关联表按该集合取子集，因此 ADSL 中的性别/年龄筛选也会同步作用于 ADTTE、ADTR、ADRS 生成的图表。条件引用任何已加载表都不存在的列时被忽略。
  - 筛选摘要显示 `命中 X / Y 例受试者 · M / N 行`（未筛选时为 `全部 Y 例受试者 · N 行`）；命中 0 例时摘要下方显示红色提示，图表进入空状态。图表页脚与导出“数据源”末尾追加 `· 已筛选：…` 描述。
  - 筛选/清除后各图表重建时保留当前分析参数、排序方式、显示开关、蜘蛛图治疗组筛选，以及森林图的试验组 / 参照组选择（若所选组仍存在）。
- **分组变量**
  - 下拉列出：`自动识别（默认）`（等同原治疗组解析：`TRTP` → `TRTA` → …）、优先治疗组候选列、其余分类字符列（不同取值 2–30 个）、取值较少的数值列（2–20 个不同值，如 `AGE`、`SEXN`，按格式化显示文本分组）；`USUBJID`/`SUBJID`/`STUDYID`/`SITEID` 与常量列不作为分组变量。
  - 所有请求模型（`PoolPlotRequest`、`KmRequest`、`WaterfallRequest`、`SpiderRequest`、`ForestRequest`、`BoxPlotRequest`）新增可选 `GroupVariable` 参数；未指定或指定的列不存在时回退自动识别。指定 `TRTP`/`TRTA` 等候选列时仍按其配对的 `TRTPN`/`TRTAN` 等序号列排序，其他变量按首次出现顺序排列分组。

---

## 图表导出（SVG / HTML / PowerPoint）

泳池图、Kaplan-Meier 曲线、瀑布图、蜘蛛图、森林图与箱线图视图的工具栏右上角都有“导出”按钮，点击后弹出三个选项：

- **导出为 SVG（矢量图）**：生成独立 `.svg` 文件，包含报告头部（eyebrow、标题、副标题、KPI 卡片）、图表本体与页脚；全部为矢量图元（`<rect>`、`<line>`、`<ellipse>`、`<path>`、`<text>`），可直接在浏览器、PowerPoint、Illustrator 或打印流程中使用。**泳池图导出额外内嵌交互层**：在浏览器中直接打开即可悬停查看与界面一致的 pointover 效果（行高亮与其他行压暗、当前行标签与数值加粗、标记放大加白环、受试者/单次缓解评估详情卡片）；在 PowerPoint、Illustrator、Word 等不执行脚本的查看器中只显示静态图表，排版不变。
- **导出为 HTML（网页报告）**：生成自包含单文件 `.html`（无外部 CSS/JS/图片依赖）。页面壳渲染标题、KPI 卡片、分组/类别摘要（KM：每组 n / 事件 / 删失 / 中位生存期与 95% CI；瀑布图与蜘蛛图：各类别例数与百分比；森林图：两组受试者 / 事件数与各亚组维度交互作用 P；箱线图：各治疗组观察记录 / 例数）与页脚，页面底部标注“临床统计图表工作台 · 导出于 yyyy-MM-dd HH:mm”，图表卡内嵌仅包含图表本体的内联 SVG，并带响应式与 `@media print` 样式。泳池图的 HTML 导出同样内嵌交互层，浏览器中悬停效果与界面一致；KM、瀑布图、蜘蛛图、森林图与箱线图导出保持静态。
- **导出为 PowerPoint（.pptx）**：生成单页 `.pptx`（幻灯片尺寸与导出的像素宽度一一对应，1 px = 9525 EMU），页面由**原生可编辑的形状与文本框**构成（矩形 / 圆角矩形 / 椭圆 / 直线 / 自定义路径 / 文本框，含渐变以外的填充、描边、虚线、阴影与透明度），可在 PowerPoint 中直接改字、改色、拖动、组合。**泳池图额外保留动态交互**：放映时条形与标签按行错开擦除/淡入；每一行上方覆盖一个 1% 透明度的点击热区（位于图表之上、卡片之下），点击某行触发的动画序列会淡出其他行的高亮带与卡片、恢复其他行标签/数值并把其余条形压暗到 42%，同时淡入当前行高亮带与明细卡片（卡片按与界面相同的规则定位在条末端右侧或左侧并夹取在图表边界内）、切换当前行受试者标签与数值标签为加粗版；点击已展开的明细卡片则关闭所有高亮并恢复全部条形。KM、瀑布图、蜘蛛图、森林图与箱线图导出为静态幻灯片（无时间轴动画）。**初始状态干净**：高亮带、明细卡片与悬停态标签（加粗标签/数值）在文件中停放在幻灯片下方的画布外，因此编辑视图的幻灯片与放映初始画面都不会显示这些悬停层；点击某行时由淡入 + 垂直路径动画（`p:animMotion`）从下方滑入到位，点击卡片或切换行时淡出。形状已在“选择窗格”中按“受试者编号 · 悬停高亮 / 条形 / 明细卡片 / 点击热区”命名，便于定位。

实现要点：

- **统一渲染路径**：图表绘制只依赖 `IChartSurface`（`PushOpacity/PushClip/PushTransform/DrawLine/DrawRectangle/DrawEllipse/DrawPath/DrawText`）。屏幕使用 `AvaloniaChartSurface` 转发到 `DrawingContext`，导出使用 `SvgChartSurface` 记录同一批调用并序列化为 SVG，因此导出结果与界面布局、颜色、图例完全一致。导出时强制 `_revealOverride = 1` 并清空悬停状态，不输出入场动画与十字准线等交互状态；KM、瀑布图、蜘蛛图、森林图与箱线图导出为静态图表。
- **泳池图交互导出**：`SvgChartSurface` 额外实现 `IInteractiveSurface`。交互式导出时，除静态主体外还预渲染：每行的隐藏悬停色带（`.sf-band`）、主体组（`.sf-body`，悬停时非当前行设为 `opacity="0.42"`）、受试者标签与数值标签的常态/悬停两套文本（`.sf-lid/.sf-lhv`、`.sf-vid/.sf-vhv`）；每个已绘制标记的常态与放大+白环两套形状（`.sf-marker` 下的 `.sf-m-idle/.sf-m-hov`）；每位受试者与每个标记的隐藏详情卡片（`.sf-tip-subject/.sf-tip-marker`），卡片与屏幕提示共用 `BuildSubjectCard/BuildMarkerCard/PaintTooltipCard`，字体、间距、颜色完全一致。末尾内嵌的轻量脚本携带行/标记几何 JSON，按与控件相同的命中规则（行区间 + 当前行内最近标记半径 + 4px）切换显隐并定位卡片（含左右翻边与边界夹取）。脚本以 `//<![CDATA[ … //]]>` 包裹，独立 SVG 仍是合法 XML，内联 HTML 也可直接执行。空数据导出、KM 图表与通用 `ChartExporter` 不输出脚本与交互元素。
- **文本**：通过 `ChartText` / `ChartTextFactory` 用 Avalonia 文本引擎测量（宽度、高度、基线、字重），SVG 中输出 `<text y = 原点 + Baseline>`，字体栈为当前字体 + `'Microsoft YaHei UI', 'PingFang SC', 'Noto Sans CJK SC', 'Segoe UI', sans-serif`；提示卡中的自动换行文本（`ChartTextFactory.CreateBlock`）按 `TextLayout` 换行结果逐行输出 `<text>`。
- **报告元数据**：由各 ViewModel 的 `BuildExportInfo()` 提供（标题、副标题、KPI 指标、分组摘要、页脚、数据源）。默认文件名 `{数据集}_{PARAMCD}_泳池图` / `{数据集}_{PARAMCD}_KM曲线` / `{数据集}_{PARAMCD}_瀑布图` / `{数据集}_{PARAMCD}_蜘蛛图` / `{数据集}_{PARAMCD}_森林图` / `{数据集}_{PARAMCD}_箱线图`（筛选治疗组时追加 `_{治疗组}`，箱线图“仅基线”时追加 `_基线`），导出宽度 1200；泳池图高度随受试者数自适应（`250 + 24 × 例数`，限制在 420–1400），KM 含风险人数表时为 560、否则 460，瀑布图与蜘蛛图为 520，森林图随行数自适应（`104 + 行数 × 36`，维度标题行按 0.84 行计，向上取整，空数据时 260），箱线图为 460。
- **PPTX 导出**：`PptxChartSurface` 与 `SvgChartSurface` 一样实现 `IChartSurface` + `IInteractiveSurface`，把同一批绘制调用记录为原生形状节点（矩形/椭圆/直线/自定义路径/文本框，保留 `sf-*` 类钩子、行号、隐藏态与透明度），`ChartExporter.BuildPptx` 复用报告头/页脚布局，`PptxExporter` 负责场景整理（泳池图把 `sf-body` 与 `sf-tip-subject` 变为组合、按条末端重定位卡片、追加透明点击热区）与 OOXML 打包（`[Content_Types].xml`、`ppt/presentation.xml`、母版/版式/主题/幻灯片及关系部件，全部用 `ZipArchive` 手写）。泳池图的时间轴由 `TimingWriter` 生成：`mainSeq` 负责入场（`wipe(right)` 与 `fade`），每个热区与每张卡片各对应一个 `interactiveSeq`（`onClick` 触发目标为对应形状，首效果 `clickEffect`、同一步骤其余效果 `withEffect`；退出用 `fade` + `style.visibility=hidden`，压暗/恢复用 `style.opacity` 强调效果）；组合目标不带 `grpId`，单形状目标带 `grpId="0"` 并登记 `bldLst`（退出动画同样用 `grpId="0"`，实测 `grpId="1"` 会导致高亮带淡出失效）。悬停层（每行的高亮带、明细卡片、悬停态标签/数值）由 `ParkHoverLayers` 整体下移 `幻灯片高度 + 140px` 停放，激活效果内附带 `path="M 0 0 L 0 -fraction"` 的 `animMotion`（`origin="layout"`、`pathEditMode="relative"`，`fraction = -(幻灯片高度 + 140) / 幻灯片高度`）将其滑回原位。
- **保存**：`ChartExportService` 调用系统保存对话框（带默认扩展名与覆盖确认），SVG / HTML 按本地路径以 UTF-8（无 BOM）写文件，PPTX 写二进制字节；非本地存储回退为 `OpenWriteAsync` 流写入；导出失败弹出模态错误提示。

---

## 统计口径与已知约定

- 泳池图与 KM 当前面向 ADTTE 长表结构：必需列为 `USUBJID`、`PARAMCD`、`AVAL`、`CNSR`；缺少时会给出明确缺失列表。`CNSR = 1` 记为删失，`CNSR = 0` 记为事件。
- 时间单位由 `PARAM` 文本推断（如包含 month → 个月，week → 周，day → 天），缺省为“个月”。
- 缓解评估标记：数据源为 ADRS 的 `PARAMCD = "OVRLRESP"` 记录，响应类别按 `AVALC` 映射（CR / PR / SD / PD，其余记为 NE）。标记时间以受试者 ADTTE 的 `STARTDT`（条形起点）为原点：`(ADRS.ADT − ADTTE.STARTDT + 1)` 天，再按当前参数的时间单位换算（月 = 天 / 30.4375，与 ADaM `AVAL` 的换算口径一致，`ADY = ADT − TRTSDT + 1`）；缺少数值 `ADT` 时回退到 `ADY`。落在 `[0, 条形持续时间]` 之外的评估不绘制（例如 PFS 事件后的评估，或 DOR 中首次缓解之前的 SD）。ADRS 中不属于当前参数受试者的记录（如 `01006`）会被忽略。
- KM 估计：乘积极限法；每个事件时点先更新生存率再记录删失标记；置信区间使用 Greenwood 方差 + 对数-对数变换（z = 1.959964），并截断在 `[0, 1]`。
- 中位生存期：首个满足 `S(t) ≤ 0.5` 的时间点；若生存率始终高于 50% 则显示“中位未达到”。中位生存期的 95% CI 由逐点置信界反推（Brookmeyer–Crowley）：下限取首个 `Lower(t) ≤ 0.5` 的时间点，上限取首个 `Upper(t) < 0.5` 的时间点，若随访期内未跌破 50% 则上限记为“未达到”。
- Log-rank 检验：多组整体检验，方差采用超几何分布并带 `(N − D)/(N − 1)` 有限样本校正，统计量服从自由度 `k − 1` 的 χ² 分布（P 值由正则化不完全伽马函数计算）；仅单个治疗组时不做检验，界面显示 `—`。
- 测试用 `adtte.xpt` 的预期结果：
  - 泳池图 OS：11 例受试者、6 例事件、5 例删失、中位持续时间 20.07 个月、范围 1.91–37.03 个月；治疗组 `150 mg QD (n=3)`、`150 mg BID (n=5)`、`200 mg BID (n=3)`。配对 `adrs.xpt` 后 OS 图共绘制 62 个标记（PR 18、SD 36、PD 8）；例如 `01001` 有 20 个标记（SD 1.64 个月起，PR 18 个，末次 PD 36.27 个月，与 OS 条形 37.03 个月相内）；PFS 图上 `01001` 的末次 PD（36.27 个月）恰好落在 PFS 事件终点；DOR 图上从首次 PR（2023-08-11）起算，绘制 19 个标记，首次缓解前的 SD 不显示。
  - KM OS：三组中位生存期分别为 11.37、31.47、22.24 个月，其中位 95% CI 依次为 5.06–未达到、16.30–未达到、22.24–23.52 个月；Log-rank χ² = 0.82，P = 0.664（自由度 2）。
  - KM PFS：三组中位生存期 1.77、9.03、7.23 个月；Log-rank χ² = 0.05，P = 0.973。
  - KM DOR：仅 1 例受试者、单个治疗组，中位 32.82 个月，不做 Log-rank 检验。
  - 瀑布图 `adtr.xpt`（`SUMDIAM`，12 例受试者）：最佳变化范围 −56.69%（`01001`）至 +48.70%（`01008`），中位 +4.65%；`150 mg QD` 3 例、`150 mg BID` 6 例、`200 mg BID` 3 例。配对 `adrs.xpt` 后 11/12 例按 `BESTRESP` 判定（`01006` 无 BESTRESP 记录，按阈值推断为 PD）：CR 0 例、PR 1 例、SD 6 例、PD 5 例，疾病控制 7 例（58.3%）；其中 `01015` 变化 +10.4% 但 ADRS 判定为 PD。不配对 ADRS 时按阈值推断为 PR 1 例、SD 7 例、PD 4 例，疾病控制 8 例（66.7%）。
  - 蜘蛛图 `adtr.xpt`（`SUMDIAM`，全部治疗组，配对 `adrs.xpt`）：12 例受试者，最长随访 1104 天，基线后共 63 次评估（每例 1–20 次）；中位最佳变化 +4.65%，最佳变化范围 −56.69%（`01001`）至 +48.70%（`01008`）；缓解类别 CR 0 例、PR 1 例、SD 6 例、PD 5 例（11/12 例来自 `BESTRESP`，`01006` 按阈值推断为 PD）。按治疗组筛选：`150 mg BID` 6 例，最长随访 1007 天，中位最佳变化 +6.97%，SD 3 例、PD 3 例；`200 mg BID` 3 例，最长随访 463 天，中位最佳变化 −15.71%，范围 −26.98% 至 +5.75%，全部为 SD。
- 瀑布图当前面向 ADTR 长表结构：必需列为 `USUBJID`、`PARAMCD`、`AVAL`（数值型）及 `BASE` / `CHG` / `PCHG` 之一（数值型）；缺少时会给出明确缺失列表。每个受试者跳过基线记录（`ABLFL = "Y"` 或 `PCHG` / `CHG` 缺失且 `AVAL ≈ BASE`），取所有基线后评估中变化百分比最小的一次作为最佳变化：优先使用 `PCHG`，其次 `CHG / BASE`、`(AVAL − BASE) / BASE`、`CHG / (AVAL − CHG)`。
- 瀑布图治疗组列同样优先 `TRTP`，依次回退 `TRTA/ARM/ACTARM/TRT01P/TRT01A`，并按序号变量排序；单位从 `PARAM` 末尾括号提取（如 `Sum of Diameter (mm)` → `mm`）。
- 瀑布图缓解类别：若配对 ADRS 中存在该受试者 `PARAMCD = "BESTRESP"` 的 `AVALC`（CR / PR / SD / PD，其余记为 NE），以 ADRS 为准并可在提示卡“缓解依据”看到 `ADRS · BESTRESP`；未配对的受试者按 RECIST 阈值推断：最佳变化 ≤ −30% 为 PR、≥ +20% 为 PD、其余为 SD（不推断 CR）。ADRS 中不属于当前参数受试者的 BESTRESP 记录不参与。
- 瀑布图坐标轴：始终包含 0% 与已显示的 RECIST 阈值（−30% / +20%），纵向范围按数据范围留白后自适应，刻度步长取 1 / 2 / 2.5 / 5 / 10 / 20 / 25 / 50 / 100…%；关闭“RECIST 阈值”开关会隐藏阈值虚线、阈值胶囊、图例阈值键与页脚提示，并在数据范围允许时缩小纵轴。
- 蜘蛛图当前面向 ADTR 长表结构：必需列为 `USUBJID`、`PARAMCD`、`VISIT` 或 `AVISIT`、`AVAL`（数值型）、`ADY` 或 `ADT`，以及 `BASE` / `CHG` / `PCHG` 之一；缺少时会给出明确缺失列表。基线点（`ABLFL = "Y"` 或变化百分比缺失且 `AVAL ≈ BASE` 的等价基线）统一归一化到第 0 天（0%），基线后评估按研究日升序连接（同一研究日按数据顺序）。变化百分比优先 `PCHG`，其次 `CHG / BASE`、`(AVAL − BASE) / BASE`、`CHG / (AVAL − CHG)`；每例最佳变化与最佳访视取所有基线后评估中变化最小的一次（并列时取最早出现）；中位最佳变化为所有受试者最佳变化的中位数。
- 蜘蛛图缓解类别与瀑布图同口径：优先取配对 ADRS 中 `PARAMCD = "BESTRESP"` 的 `AVALC`（CR / PR / SD / PD，其余记为 NE），缺失时按 RECIST 阈值推断（≤ −30% 为 PR、≥ +20% 为 PD、其余为 SD，不推断 CR）。按治疗组筛选时只绘制所选组受试者，KPI、缓解 chip、图例与页脚统计均仅针对所选组；横轴研究日与纵轴变化百分比按所选组数据重新自适应，页脚与 KPI 说明标注筛选条件与总例数，导出文件名追加所选治疗组。
- 蜘蛛图坐标轴与阈值：始终包含 0% 与已显示的 RECIST 阈值（−30% / +20%），横轴刻度步长取 1 / 2 / 5 / 10 / 20 / 25 / 50 / 100 / 200 / 250 / 500 / 1000 / 2000 / 5000 天；关闭“RECIST 阈值”开关会隐藏阈值虚线、阈值胶囊、图例阈值键与页脚提示，并在数据范围允许时缩小纵轴。
- 森林图当前面向 ADTTE（可选配对 ADSL）：必需列为 `USUBJID`、`PARAMCD`、数值型 `AVAL`、数值型 `CNSR` 及治疗组变量（`TRTP` → `TRTA/ARM/ACTARM/TRT01P/TRT01A`），否则给出明确缺失列表。每个 `PARAMCD` 下按 `USUBJID` 取首条记录，缺少可解析 `AVAL` / `CNSR` 的记录计入“剔除缺失记录”。试验组默认为组显示顺序中的最后一组、参照组为第一组（样本数据为 `200 mg BID vs 150 mg QD`）；两者相同时给出错误提示。
- 森林图亚组变量：优先读取配对 ADSL（按 `USUBJID` 关联；同目录 `adsl*.xpt` 自动兜底），ADSL 缺失该列时回退到 ADTTE 自身；维度依次为年龄（`AGE` 数值：`<65 岁` / `≥65 岁`）、性别（`SEX`：`F` → 女性、`M` → 男性）、种族（`RACE`：`ASIAN` → 亚洲人、`WHITE` → 白人、`BLACK OR AFRICAN AMERICAN` → 黑人/非裔美国人 等，其余保留原值）、ECOG 评分（`ECOGBL` / `ECOG`，按字母顺序）、临床分期（`MHCLSTA` / `CLINSTG` / `STAGE`）、研究部分（`STUPAR`）。仅纳入试验组 / 参照组受试者，且每个维度至少要有两个非空分类才会展示（因此样本中默认的 `200 mg BID vs 150 mg QD` 共 6 例受试者全部为 `<65 岁` 且同属 `Dose Escalation`，只显示“总体”行，页脚仍会标注“亚组变量来自 ADSL”）。
- 森林图统计量：Peto 单步法，log HR = (O − E) / V，其中 V = Σ d·(n₁/n)·(n₂/n)·(n − d)/(n − 1) 按事件时点累计；SE(log HR) = 1/√V，95% CI = exp(log HR ± 1.959964·SE)，Log-rank P 为 (O − E)² / V 在自由度 1 下的 χ² 尾概率；任一组无受试者或该比较无事件 / 方差为 0 时 HR 记为 `NE`。HR 保留两位小数（如 `0.93 (0.13–6.88)`），P 值保留三位小数（小于 0.001 记作 `<0.001`，缺失记作 `—`）。
- 森林图交互作用检验：对同一维度内所有可估计的亚组，以逆方差权重 wᵢ = 1/SEᵢ² 计算加权均值 θ̄，Q = Σ wᵢ(θᵢ − θ̄)²，在自由度 k − 1 下取 χ² 尾概率；可估计亚组少于 2 个时不做检验（P = `—`）。
- 测试用 `adtte.xpt` / `adsl.xpt` 的森林图预期结果：
  - OS 默认（`200 mg BID vs 150 mg QD`，不配对 ADSL）：总体 2/3 vs 2/3，HR 0.93（95% CI 0.13–6.88），Log-rank P = 0.946；无亚组行（两组的 6 例受试者在 ADTTE 自带的“研究部分”中同属 `Dose Escalation`，只有一个分类）；PFS 默认：2/3 vs 3/3，HR 1.04（0.12–8.92），P = 0.971。
  - OS `150 mg BID vs 150 mg QD` 配对 `adsl.xpt`：总体 2/5 vs 2/3，HR 0.44（0.05–3.66），Log-rank P = 0.444；“年龄”维度 `<65 岁` HR 0.44（0.05–3.66）、`≥65 岁` 为 NE（0/1 vs 0/0）；“研究部分”维度 `Dose Escalation` HR 0.45（0.04–4.60）、`MTD/RP2D Dose Case Expansion` 为 NE（1/2 vs 0/0）；两个维度均只有 1 个可估计亚组，交互作用 P 显示 `—`。不配对 ADSL 时仅保留“研究部分”维度。
  - OS `150 mg BID vs 200 mg BID` 配对 `adsl.xpt`：总体 2/5 vs 2/3，HR 0.30（0.03–3.16），Log-rank P = 0.317；“年龄”维度 `<65 岁` HR 0.30（0.03–3.16）、`≥65 岁` 为 NE（0/1 vs 0/0）；“研究部分”维度 `Dose Escalation` HR 0.08（0.00–1.46）、`MTD/RP2D Dose Case Expansion` 为 NE（1/2 vs 0/0）。
- 箱线图面向任意含 `USUBJID`、`PARAMCD` 与数值型 `AVAL` 的数据集（BDS / ADTR / ADTTE 等）：缺少列时给出明确缺失列表；`AVAL` 缺失或非数值的匹配记录跳过并计数（页脚提示“跳过缺失记录 N 条”）。分组变量与治疗组解析规则一致（`TRTP` → `TRTA/ARM/…`，按 `TRTPN` 等排序）；无治疗组变量时全部观测合并为一组“全部受试者”。
- 箱线图统计口径：Q1 / 中位数 / Q3 采用线性插值分位数（R type 7，等价 numpy 默认）；IQR = Q3 − Q1；须线端点为 1.5 × IQR 围栏内最远的实际观测值（不截断到围栏）；超出须线的观测记为离群值；均值为算术平均；合并四分位数基于全部纳入观测（不按组加权）。
- 箱线图基线筛选：仅当数据存在 `ABLFL` 列时工具栏显示“基线记录”开关；开启后只保留 `ABLFL = "Y"`（不区分大小写）的记录，若没有基线记录则给出错误提示。`PARAMCD` 可选项来自数据中拥有数值记录且有受试者的参数；单位从 `PARAM` 末尾括号提取（如 `Sum of Diameter (mm)` → `mm`），坐标轴标题在参数名未带括号时自动追加“（单位）”。个体数据点使用按组与序号确定的抖动位置，不随重绘变化。
- 测试用数据集的箱线图预期结果：
  - `adtr.xpt`（`SUMDIAM`）：全部记录 75 条 / 12 例受试者 / 9 个离群值，三组观察数 25 / 34 / 16（受试者 3 / 6 / 3）；`150 mg QD` 须线 6.8–21.6、中位数 9.0、离群值 27、134.1、162.8；`150 mg BID` 须线 15.4–25.3、离群值 48.2、65.6、105.8、116.8；`200 mg BID` 须线 16.1–31.5、离群值 78.3、82.8；仅基线（`ABLFL = Y`）：12 条 / 12 例 / 1 个离群值（`150 mg BID` 105.8），合并中位数 24.8、Q1–Q3 18.55–55.725。
  - `adtte.xpt`：OS 共 11 条 / 11 例、无离群值，合并 Q1 8.21、中位数 20.07、Q3 27.50，三组中位数依次为 11.37（`150 mg QD`）、20.07（`150 mg BID`）、22.24（`200 mg BID`）；PFS 共 11 条 / 11 例、1 个离群值（`150 mg BID` 33.08），合并中位数 3.71、Q1–Q3 1.77–12.12。
- 侧栏中未接入的预留插槽（`ChartCatalog` 中 `IsAvailable: false`）由 `PlannedChartViewModel` 展示规划说明与所需数据集；当前六个图表插槽均已接入。
