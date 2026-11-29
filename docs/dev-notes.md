# 开发记录

## 2026-11-19：WPF日志文字清晰度

- 用户反馈总控日志面板文字发虚，并授权执行各仓库回归测试。
- Logger.Wpf两个面板的外层Border同时包含DropShadowEffect与全部文字；已在总控WPF集成测试中先复现：两例均因文字祖先带位图效果失败。
- 修复计划：使用标准XAML将阴影放到独立无内容背景层，保留原外框与文字布局；内容层不再继承Effect，不改业务日志、过滤或系统ClearType设置。

- 已调整两个XAML：保留独立装饰阴影Border，原内容Border不带Effect。代码行为与字体尺寸不变，等待回归复验。

- 首轮全仓库回归Serilog两类夹具并发替换静态Log.Logger而互相串日志；逐类隔离运行2/2、3/3通过，证实测试隔离问题。将两类加入同一xUnit集合串行，未更改Serilog组件逻辑。

- 结果：两种面板实际日志/富文本文本已呈现且没有Effect祖先，清晰度回归2/2通过；统一方案最终14个程序集763项全部通过，Serilog5/NLog2/SQLite4通过。整理装饰层XAML缩进后再执行最终验证。

- 最终源代码复验完成：统一方案14个测试程序集763/763、0失败0跳过；Logger.NLog2/2、Serilog5/5、SQLite4/4。总控实际预览再次加载5页签、运行设计器并有序关闭，退出0；渲染图片已检查。

- 2026-11-19：按用户要求把LogPanelControl日志行左侧AccentBar的CornerRadius改为0，使等级灯呈直角条形；保留原5宽度、等级颜色和日志行布局。仅静态XAML外观调整，不新增或运行单元测试，执行总控WPF构建确认接入。

- 2026-11-21排查Serilog/NLog在VS显示未运行：CLI Debug分别5/5、2/2通过；实际VS提示所选测试无法全部发现。两个测试程序集因csproj禁用GenerateTargetFrameworkAttribute而缺少目标框架属性，直接VSTest诊断错误推断.NETCoreApp v1.0（SQLite正常为v8.0）。先仅移除此禁用项，恢复SDK框架元数据，待VS发现/运行复验；不改日志业务逻辑或NLog临时输出路径。

- 2026-11-21日志测试VS复验完成：仅恢复两个测试项目TargetFrameworkAttribute生成，新DLL均标识.NETCoreApp v8.0。用户VS内实际点击Serilog组5/5、NLog组2/2通过，未运行7→0，警告清除；两个Debug构建0警告0错误，NLog临时输出路径无须修改。报告docs/testing/2026-11-21-vs-logger-tests.md，诊断artifacts/test-results/logger-investigation/。未提交；Auto仓库先前Designer夹具修复保持原状态。

- 2026-11-21用户确认提交VS日志测试识别修复：两个测试csproj恢复目标框架属性生成，验证记录包含CLI与VS实跑Serilog5/5、NLog2/2通过。仅提交日志仓库相关四个文件，不混入Auto先前未提交测试修复，不推送远程。

- 2026-11-28：按截图将 LogPanelControl 日志行改为紧凑单行布局，保留 ListBox 回收虚拟化、时间/等级颜色和消息省略显示；移除卡片边框、圆角徽章、行间距、悬停/选中模板状态及未使用的行装饰资源，以减少每条日志的视觉元素和模板工作。

- 2026-11-28：将 LogTextPanelControl 的 MaxLogEntries 默认值从 3000 调整为 500，降低 RichTextBox 默认文档的最大日志条数。

- 2026-11-28：为 LogPanelControl 增加 LogFontFamily 与 LogFontSize 依赖属性，默认 Consolas 11 号，应用于时间、等级和消息列；字体大小校验为大于零的有限数值。

- 2026-11-28：恢复 LogPanelControl 日志行的消息悬停提示；紧凑行模板调整时曾移除原有 ToolTip 绑定。

- 2026-11-29：为 WinForms/WPF LogPanelControl 增加原生 Default/Industrial 主题，工业主题使用石墨色外框、标题栏和日志区，搭配高对比文字/等级色；两个对应 Demo 的日志面板启用工业主题。

- 2026-11-29：为 WinForms 的 WPF 宿主包装控件转发 WPF LogPanelControl.Theme，并在 WpfHostForm 的实际宿主及示例代码中设为 Industrial，避免打开宿主后回落到默认主题。

- 2026-11-29：WinForms/WPF 双击日志详情弹窗跟随面板主题；详情文本选区改用可读的蓝底白字，WinForms 弹窗关闭后保留的日志行选中状态沿用主题配色。

- 2026-11-29：详情弹窗的 WinForms“关闭”按钮跟随工业主题切换为深色扁平外观，增加悬停/按下反馈；默认主题保留系统按钮样式。

- 2026-11-29：统一 NuGet 版本从 1.0.8 升至 1.0.9，包含双击详情弹窗主题跟随改动，发布八个库。

- 2026-11-29：统一 NuGet 版本从 1.0.7 升至 1.0.8，准备发布八个库的 NuGet 包。

- 2026-11-28：将 WinForms LogPanelControl 的筛选、复制、清空按钮改为扁平样式，增加轻量悬停/按下底色，并以蓝色和危险红区分操作。

- 2026-11-28：统一 NuGet 版本升至 1.0.7（从 1.0.6 修订号递增），同步发布说明；8 个库均成功生成 Release 包，等待 NuGet API Key 后发布。

