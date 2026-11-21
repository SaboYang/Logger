# Visual Studio日志测试未运行排查

日期：2026-11-21。仓库：WpfApp1。

## 现象与证据

用户在VS的测试资源管理器中运行Logger.Serilog.Tests/Logger.NLog.Tests，立即中止、执行0项，7项保持“未运行”。VS输出提示“并非来自所选测试运行的所有测试均可发现，请确保生成测试项目”。

命令行项目入口可以发现并运行：Serilog 5/5、NLog 2/2。说明日志业务和测试断言可执行，问题在VS发现/启动所需的程序集元数据。

反射对比：

| 程序集 | 修复前TargetFrameworkAttribute | 修复后 |
| --- | --- | --- |
| Logger.Serilog.Tests | 缺失 | .NETCoreApp,Version=v8.0 |
| Logger.NLog.Tests | 缺失 | .NETCoreApp,Version=v8.0 |
| Logger.Sqlite.Tests（对照） | .NETCoreApp,Version=v8.0 | 未修改 |

两个测试项目均显式设置GenerateTargetFrameworkAttribute=false。直接VSTest诊断在修复前将Serilog程序集推断为.NETCoreApp,Version=v1.0，与net8.0实际目标不一致。

## 修复

仅从两个测试csproj移除GenerateTargetFrameworkAttribute=false，恢复SDK默认框架属性生成。保持GenerateAssemblyInfo=false和其他配置，不改日志适配器、测试断言、包版本或NLog临时输出路径；无需清理或删除VS缓存。

## 验证

- 两个Debug测试项目分别构建成功，0警告0错误。
- 新DLL反射确认TargetFrameworkAttribute均为.NETCoreApp,Version=v8.0。
- 修复前后直接VSTest诊断对照，测试列表包含全部5项Serilog测试。
- 实际操作用户正在使用的DeviceControl.Workspace VS窗口：先运行Serilog组5/5通过，再运行NLog组2/2通过；测试资源管理器的“未运行”从7降到0，警告清除。
- 没有重跑其余959项；它们在VS中的既有绿色结果不计为本轮新验证。

命令行和诊断证据位于artifacts/test-results/logger-investigation/：
serilog-debug.trx、nlog-debug.trx、serilog-direct-before.log、serilog-direct-after.log。

本次变更未提交。此前Auto仓库Designer测试修复保持原状态，未混入本次日志仓库变更。
