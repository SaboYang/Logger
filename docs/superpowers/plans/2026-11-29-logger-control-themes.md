# 日志控件主题实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** 为 WinForms 与 WPF 日志面板增加原生 `Default`/`Industrial` 主题，两个 Demo 展示工业主题。

**Architecture:** 两个 UI 项目各自定义主题枚举并在现有渲染层应用配色。默认主题不改变既有外观；Demo 只设置日志控件主题，不改整个窗口主题。

**Tech Stack:** C# 7.3、WinForms、WPF XAML、.NET Framework 4.8 / .NET 8 Windows。

**Spec:** `docs/superpowers/specs/2026-11-29-logger-control-themes-design.md`

## Global Constraints

- 默认主题保持现有样式。
- 工业主题使用深石墨色表面、可读前景色和高对比等级色。
- WinForms/WPF 各自实现主题属性，不增加跨平台主题抽象或依赖。
- 不在运行时创建 WPF 控件。

## Review Focus

- `Default` 切换保持现有颜色、按钮状态与日志等级显示。
- `Industrial` 下筛选、搜索、滚动、选择和消息提示仍可用。
- Demo 主题仅应用到日志控件，不污染宿主窗口其他控件。
- WinForms 高 DPI 下颜色/边框不依赖固定像素绘制。
- WPF 主题切换后资源绑定和虚拟化行的颜色一致。

---

### Task 1: WinForms 主题

**Files:**
- Create: `Logger.WinForms/Controls/LogPanelTheme.cs`
- Modify: `Logger.WinForms/Controls/LogPanelControl.Render.cs`

**Interface:** `LogPanelTheme { Default, Industrial }`；`LogPanelControl.Theme` 默认 `Default`。

- [ ] 为 `Theme` 属性及枚举值验证添加/更新可执行验证，覆盖默认值和工业主题颜色。
- [ ] 在控件现有渲染方法中集中应用面板、操作区、按钮、搜索框、网格、时间和消息颜色；保留等级语义色并选用深色适配色。
- [ ] 构建 `Logger.WinForms` 的 `net48` 与 `net8.0-windows` 目标。

### Task 2: WPF 主题

**Files:**
- Create: `Logger.Wpf/Controls/LogPanelTheme.cs`
- Modify: `Logger.Wpf/Controls/LogPanelControl.xaml`
- Modify: `Logger.Wpf/Controls/LogPanelControl.xaml.cs`

**Interface:** `LogPanelTheme { Default, Industrial }`；`LogPanelControl.Theme` 依赖属性默认 `Default`。

- [ ] 通过静态 XAML 资源及主题触发器维护两套样式，不在代码中动态创建控件。
- [ ] 确保标题、搜索区、操作按钮、日志表面和虚拟化行在两个主题下都有可读配色。
- [ ] 构建 `Logger.Wpf` 的 `net48` 与 `net8.0-windows` 目标。

### Task 3: Demo 展示

**Files:**
- Modify: `Logger.WinForms.Demo/MainForm.cs`（主日志面板实例）
- Modify: `Logger.Extensions.Logging.Demo/MainWindow.xaml`

- [ ] 在两个 Demo 的主日志面板实例设置 `Theme=Industrial`。
- [ ] 构建两个 Demo 项目，确认库默认主题仍未被 Demo 改写。

### Task 4: 记录与收尾

**Files:**
- Modify: `docs/dev-notes.md`

- [ ] 记录主题枚举/API、配色范围和 Demo 设置。
- [ ] 检查最终差异及所有目标框架构建结果。
