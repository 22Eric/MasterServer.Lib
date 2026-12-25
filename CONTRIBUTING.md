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

## API 注释和兼容性

- 九个包的公开类型、成员及可重写扩展点使用中文 XML 注释。补全具体的 `summary`、`param`、`typeparam` 和非 void 方法的 `returns`。写明单位、默认值、失败表现及资源归属，重载的替代方案用带签名的 `see cref` 链接。不要用空标签或关闭 CS1591 通过检查。
- 按[架构记录](ARCHITECTURE.md#api-兼容与升级计划)标记入口。推荐提示属于文档。更改可见性、加入编译警告或删除成员时，另行评估调用方、迁移路径及版本边界。
- `python -B eng/verify_plc.py` 检查每个 DLL 旁的同名 XML。测试项目为检查包引用而复制 XML。源码与消费端均通过反射核对说明、参数、返回值、推荐链接和兼容特性。新增公开签名形式时同步扩展 [ApiDocumentationTests](MasterServer.Lib.Plc.Tests/ApiDocumentationTests.cs) 的文档 ID 检查。
- 人工检查时，在独立项目引用本地候选包，悬停查看单点及数组的两个 Read 重载、ReadResult、PlcConfig.LoadFile 和 ServiceInstaller.BeginLifetimeScope。确认描述与实际行为一致。不同 IDE 对列表和链接的呈现可能不同。

## 自动化与发布边界

[自动检查](.github/workflows/verify-plc.yml)用于 main 推送和同库 PR，不获取发布凭据。[手动工作流](.github/workflows/publish-nuget.yml)只接受本仓库受保护的 main 分支。先选包组，再选择操作。

| operation | publish_version | 行为 |
| --- | --- | --- |
| `verify`（默认） | 留空 | 双模式测试、检查包集合并保留一天的 Actions 产物，不登录 NuGet |
| `verify-auth` | 留空 | 同上，另在独立作业验证 OIDC 换证，只判断是否成功，不下载或推送产物 |
| `publish` | 指定准确的新版本 | 仅在明确授权发布后使用。测试通过后获取本次产物，核对摘要，登录并依次上传指定组 |

基础库组 `infrastructure` 依次处理 Logging、Ioc、Logging.NLog 和 Utils。PLC 组 `plc` 检查 NuGet.org 上对应 Logging 版本后，依次处理 Plc、Modbus、ModbusRtu、Mc、S7Net。OPC 不在清单内。版本以项目 VersionPrefix 为准，必须使用新的三段式稳定版本号。重复版本会跳过，部分失败时先核查线上包再重试。

`nuget` 环境只允许 main 分支。NuGet 策略须绑定本仓库、`publish-nuget.yml` 和该环境，并限定九个已维护包。仅登录验证及正式发布作业具有 `id-token: write`，不检出源码。通过固定提交的 NuGet/login 获取短期凭据，不把密钥存入代码、日志或仓库设置。更新动作时同步核对允许清单。登录验证不能证明某次包上传一定获准。
