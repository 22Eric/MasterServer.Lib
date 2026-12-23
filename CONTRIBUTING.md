# 维护与贡献

后续功能、缺陷、版本计划和文档直接在 MasterServer.Lib 维护。使用短分支和小范围提交，说明关联问题、兼容性、验证命令及未覆盖场景。涉及采集模型或驱动扩展时先查阅[架构记录](ARCHITECTURE.md)，优先复用现有 SDK。引入外部代码前核对来源、许可和再分发要求。

## 日常验证

使用 Git、Python 3.9+、.NET 8 SDK 和运行时，在仓库根目录执行。

```bash
dotnet build MasterServer.Lib.sln -c Release
dotnet test MasterServer.Lib.sln -c Release --no-build
python eng/verify_plc.py
```

最后一步使用独立的临时输出和 NuGet 缓存，先测试源码，再测试本次生成的包。两轮必须具有相同的测试列表，所有用例通过，并运行模拟计数器和四种 XML 绑定。脚本还核对实际还原的包、DLL、嵌入源码、仓库提交、许可和依赖声明。

- 无网络时，可在命令末尾添加 `--dependency-source <本机完整的依赖包目录>`。该模式跳过在线漏洞公告查询。
- 如需与已发布版本对照，将[基线表](docs/NUGET-BASELINE.md)中的九个官方 nupkg 按 `包名.版本.nupkg` 放入同一目录，增加 `--published-source <该目录>`。第三轮会从独立包源和缓存运行相同测试与示例。仅使用可信来源的包。该模式要求项目版本与基线一致。
- 如需保留候选包，可加 `--release artifacts/plc` 和 `--infrastructure-release artifacts/libs`，要求输出目录尚不存在。这些参数只复制文件。
- 修改对外方法、默认行为、驱动配置或依赖时同步更新包 README、测试、[架构记录](ARCHITECTURE.md)和[第三方声明](THIRD-PARTY-NOTICES.md)。避免提交现场 XML、凭据、内部日志及生成物。

## 自动化与发布边界

[自动检查](.github/workflows/verify-plc.yml)用于 main 推送和同库 PR。[手动工作流](.github/workflows/publish-nuget.yml)只接受 main 的空版本验证。基础库组四个包，PLC 组五个包。Actions 固定完整提交，更新前同步核对仓库的允许清单。

当前没有发布任务。未来启用发布前需单独核实分支保护、Trusted Publishing 绑定和包范围，评审权限与许可，再使用新版本号。先处理 Logging 与其依赖者，再按核心库、驱动的顺序验证，Modbus 先于 ModbusRtu。仓库可见性和发布授权单独决定。
