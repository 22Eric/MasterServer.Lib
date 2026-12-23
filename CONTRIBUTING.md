# 维护与贡献

后续功能、缺陷、版本计划和文档直接在 MasterServer.Lib 维护。使用短分支和小范围提交，说明关联问题、兼容性、验证命令及未覆盖场景。涉及采集模型或驱动扩展时先查阅[架构记录](ARCHITECTURE.md)，优先复用现有 SDK。引入外部代码前核对来源、许可和再分发要求。

## 从反馈到合并

1. 确认问题属于[九个在维护包](README.md#维护范围)。优先维护当前稳定版和主分支，旧版本回移逐项评估。个人维护按可用时间安排，优先处理安全和数据正确性问题，再处理回归、文档和功能建议。无需在多个仓库重复提交。
2. 搜索已有 Issue。使用[反馈表单](https://github.com/22Eric/MasterServer.Lib/issues/new/choose)说明包版本、环境、最小复现和预期结果。设计变更请先说明现有做法及兼容性代价。可能影响安全的问题请走[私下渠道](SECURITY.md)，不要创建普通 Issue 或 PR。
3. 从最新 main 建立短分支。用模拟数据或回环测试复现，补充修复前失败、修复后通过的测试。不要提交生产点表、地址、证书、账号、密钥、原始日志或包含这些信息的截图。禁止使用生产设备验证写入。
4. 向 main 提交小范围 PR，说明受影响的包、API 与 XML 兼容性、验证结果和未验证项。纯文档改动请核对链接、示例及模板，涉及随包 README 时也运行双模式验证。当前自动检查只运行同库 PR 和 main 推送，未运行的检查需要在本地补齐并说明。

## 第三方代码与许可

仅提交自己有权贡献的内容，保留已有版权行和 [MIT 全文](LICENSE)。新增依赖、引用外部代码或素材时，请在 PR 给出原始链接、固定版本或提交、作者、许可依据、修改范围和分发条件。核对传递依赖及实际随包文件，同步更新[第三方声明](THIRD-PARTY-NOTICES.md)。不确定权属时先说明需求，暂不附上相关代码、二进制或资源。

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
