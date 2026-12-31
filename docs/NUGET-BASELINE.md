# NuGet 发布基线与迁移差异

## 2026-12-31 · PLC 2.5.1 与基础库 2.1.2

[PR #7](https://github.com/22Eric/MasterServer.Lib/pull/7) 合并至 [5ac4e66](https://github.com/22Eric/MasterServer.Lib/commit/5ac4e66bc6b71f7f36a718c76f0785d25c728f24)。[主分支检查](https://github.com/22Eric/MasterServer.Lib/actions/runs/52883096719)及 [Trusted Publishing](https://github.com/22Eric/MasterServer.Lib/actions/runs/52883281732) 通过。五个 PLC 包已发布，基础库沿用 2.1.2。

- [PLC-06 修复](../ARCHITECTURE.md#plc-06-点位状态修复251)涵盖首次有效读回、旧驱动缓存、Modbus 站号和写入快照。建议核心与所用驱动一起升级。保留公开 API、XML 配置及原有第三方依赖。
- 从 NuGet.org 下载五个 PLC 正式包，核对版本及仓库提交。除仓库签名外，包内文件与发布工作流产物逐一相同。连同四个基础包执行 `dotnet nuget verify --all`，九包验签通过，XML 说明共 457 条。
- 在 .NET 8.0.428 执行 `python -B eng/verify_plc.py --published-source <正式包目录>`，项目、隔离本地包和正式包测试列表一致，各 228 项通过，模拟计数器与四种 XML 示例均通过。另用空缓存直接从 NuGet.org 还原配置示例，核对五个 PLC 包和 Logging 的摘要，严格编译和四种 XML 绑定通过。未验证实机、物理串口和跨班次运行。

| 包 | 稳定版 | 官方 nupkg 的 SHA-256 |
| --- | --- | --- |
| [MasterServer.Lib.Logging](https://www.nuget.org/packages/MasterServer.Lib.Logging/2.1.2) | 2.1.2 | `8397539c95b329634870df3387936ef19b4a51f92533cbde709b4bc104942d1e` |
| [MasterServer.Lib.Ioc](https://www.nuget.org/packages/MasterServer.Lib.Ioc/2.1.2) | 2.1.2 | `b9bc9a785c932f9e82ca52dc53fcd5b6ecf21ce81db769d32e327e6ba3ec9069` |
| [MasterServer.Lib.Logging.NLog](https://www.nuget.org/packages/MasterServer.Lib.Logging.NLog/2.1.2) | 2.1.2 | `9ca90388aea6b1cc831b2c793a148706a07f7252987e6aa03c41e5d1b4b8e706` |
| [MasterServer.Lib.Utils](https://www.nuget.org/packages/MasterServer.Lib.Utils/2.1.2) | 2.1.2 | `0a2cad3be3f56a09d92aa50af489f6eadaed414bc007a307d32a7904e08e1a13` |
| [MasterServer.Lib.Plc](https://www.nuget.org/packages/MasterServer.Lib.Plc/2.5.1) | 2.5.1 | `59589739fd7749ed3b232ab263871178efa51c3f0ee31e692185fa6ec96c7960` |
| [MasterServer.Lib.Plc.Modbus](https://www.nuget.org/packages/MasterServer.Lib.Plc.Modbus/2.5.1) | 2.5.1 | `de710dd65eab797fff79befaf0ad32bdac54a1fc03904e31728e15782a486ba6` |
| [MasterServer.Lib.Plc.ModbusRtu](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu/2.5.1) | 2.5.1 | `07c926841dd9931046499ad280f6d50147bb8202e6935a36166b2ad1ed3bcd30` |
| [MasterServer.Lib.Plc.Mc](https://www.nuget.org/packages/MasterServer.Lib.Plc.Mc/2.5.1) | 2.5.1 | `1f86ef748dfc20b4bdb310934e491a58fda57e816e37a4e8a9f4f434fb7fda3e` |
| [MasterServer.Lib.Plc.S7Net](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net/2.5.1) | 2.5.1 | `1850cfbfe0ed58495fcea2d97557ff8d8a811d21e81f139dfad1e342abb973cf` |

## 2026-12-30 · PLC 2.5.0 与基础库 2.1.2

[PR #5](https://github.com/22Eric/MasterServer.Lib/pull/5) 合并至 [7f28bab](https://github.com/22Eric/MasterServer.Lib/commit/7f28bab5c6a60b94031698ba8522f851c32bf1fc)。[主分支检查](https://github.com/22Eric/MasterServer.Lib/actions/runs/52690933953)及 [Trusted Publishing](https://github.com/22Eric/MasterServer.Lib/actions/runs/52691178177) 通过。发布五个 PLC 包，基础库沿用 2.1.2。

- 核心和使用的驱动请一起升级。新增[点位状态与读回](../MasterServer.Lib.Plc/README.md#点位状态与读回)。[新建模板](PLC-04-XML.md)显式开启分组并限长 32，旧 XML、直接构造与保存规则保持兼容。未新增废弃警告，见[迁移指南](PLC-API-COMPATIBILITY.md)。
- 从 NuGet.org 下载五个 PLC 包，与既有基础包一起执行 `dotnet nuget verify --all`，核对版本、仓库提交、签名和 457 条 XML 文档。除仓库签名外，五包逐文件内容与发布工作流产物一致。
- 在 .NET SDK 8.0.428 执行 `python -B eng/verify_plc.py --published-source <正式包目录>`，项目、本地包、正式包三种模式各 221 项测试通过，另通过模拟计数器和四种 XML 示例。另用空缓存直接从 NuGet.org 还原五包，摘要一致，严格编译及离线客户端通过。[综合验收](PLC-2.5.0-VERIFICATION.md)覆盖模拟断线与并发写入，未覆盖真实设备、物理串口和跨班次负载。

| 包 | 稳定版 | 官方 nupkg 的 SHA-256 |
| --- | --- | --- |
| [MasterServer.Lib.Logging](https://www.nuget.org/packages/MasterServer.Lib.Logging/2.1.2) | 2.1.2 | `8397539c95b329634870df3387936ef19b4a51f92533cbde709b4bc104942d1e` |
| [MasterServer.Lib.Ioc](https://www.nuget.org/packages/MasterServer.Lib.Ioc/2.1.2) | 2.1.2 | `b9bc9a785c932f9e82ca52dc53fcd5b6ecf21ce81db769d32e327e6ba3ec9069` |
| [MasterServer.Lib.Logging.NLog](https://www.nuget.org/packages/MasterServer.Lib.Logging.NLog/2.1.2) | 2.1.2 | `9ca90388aea6b1cc831b2c793a148706a07f7252987e6aa03c41e5d1b4b8e706` |
| [MasterServer.Lib.Utils](https://www.nuget.org/packages/MasterServer.Lib.Utils/2.1.2) | 2.1.2 | `0a2cad3be3f56a09d92aa50af489f6eadaed414bc007a307d32a7904e08e1a13` |
| [MasterServer.Lib.Plc](https://www.nuget.org/packages/MasterServer.Lib.Plc/2.5.0) | 2.5.0 | `8e5c79b571fd8cf74b4ed7afbe3ea8cfe73ff599ace21ff427fc91faa8d84dc9` |
| [MasterServer.Lib.Plc.Modbus](https://www.nuget.org/packages/MasterServer.Lib.Plc.Modbus/2.5.0) | 2.5.0 | `d8c689b621974a826c54c13fa71097c6809e3ba887562222935b74d921ddfc99` |
| [MasterServer.Lib.Plc.ModbusRtu](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu/2.5.0) | 2.5.0 | `8b19be635eb3cd21337529b81756eb7be28c397239413b42a2b753a89705c8c1` |
| [MasterServer.Lib.Plc.Mc](https://www.nuget.org/packages/MasterServer.Lib.Plc.Mc/2.5.0) | 2.5.0 | `c29b1c2ccc3a96d44702fd680d9b83208b76eaeba358277bea2d97e01e01a0fa` |
| [MasterServer.Lib.Plc.S7Net](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net/2.5.0) | 2.5.0 | `aedceb74ecb6f1045e072ab9d6e146799f812d6540c6663077aa69c0c28ec4af` |

## 2026-12-28 · PLC 2.4.1 与基础库 2.1.2

[PR #3](https://github.com/22Eric/MasterServer.Lib/pull/3) 合并至 [e2e3126](https://github.com/22Eric/MasterServer.Lib/commit/e2e31260a97a49515c590d17954e3d8689553206)，[主分支检查](https://github.com/22Eric/MasterServer.Lib/actions/runs/52213463081)通过。[Trusted Publishing](https://github.com/22Eric/MasterServer.Lib/actions/runs/52213665294) 发布五个 PLC 包，四个基础包保持 2.1.2。

- 核心与使用的驱动建议同时升级。MC 短字符串会清零预留区内的剩余字，请核对独占范围和 D/M 地址。分组默认值仍为 `false / 0`。使用成功样本的 `ReadCompletedAt` 判断新鲜度，原 `Timestamp` 仍为样本创建时间。见[架构记录](../ARCHITECTURE.md)。
- 从 NuGet.org 回读九包并用 `dotnet nuget verify --all` 验签，核对版本、来源提交和 427 条 XML 文档。五个 PLC 包除仓库签名外，逐文件内容与发布工作流产物一致。下表为官方签名包摘要。
- .NET SDK 8.0.428 执行 `python -B eng/verify_plc.py --published-source <正式包目录>`，源码、本地包和官方包的测试列表一致，各通过 196 项、模拟计数和四种 XML。另以空缓存从 NuGet.org 还原五个 PLC 包并运行模拟计数和四种 XML，包摘要与下表一致。未验证实机、物理串口、MC ASCII、UDP、远程口令、跨班次长稳或旧宿主。

| 包 | 稳定版 | 官方 nupkg 的 SHA-256 |
| --- | --- | --- |
| [MasterServer.Lib.Logging](https://www.nuget.org/packages/MasterServer.Lib.Logging/2.1.2) | 2.1.2 | `8397539c95b329634870df3387936ef19b4a51f92533cbde709b4bc104942d1e` |
| [MasterServer.Lib.Ioc](https://www.nuget.org/packages/MasterServer.Lib.Ioc/2.1.2) | 2.1.2 | `b9bc9a785c932f9e82ca52dc53fcd5b6ecf21ce81db769d32e327e6ba3ec9069` |
| [MasterServer.Lib.Logging.NLog](https://www.nuget.org/packages/MasterServer.Lib.Logging.NLog/2.1.2) | 2.1.2 | `9ca90388aea6b1cc831b2c793a148706a07f7252987e6aa03c41e5d1b4b8e706` |
| [MasterServer.Lib.Utils](https://www.nuget.org/packages/MasterServer.Lib.Utils/2.1.2) | 2.1.2 | `0a2cad3be3f56a09d92aa50af489f6eadaed414bc007a307d32a7904e08e1a13` |
| [MasterServer.Lib.Plc](https://www.nuget.org/packages/MasterServer.Lib.Plc/2.4.1) | 2.4.1 | `69f3af5f78235b2f94de0fc08a0b98c2895cf3383506c5c642a04f8396e3464f` |
| [MasterServer.Lib.Plc.Modbus](https://www.nuget.org/packages/MasterServer.Lib.Plc.Modbus/2.4.1) | 2.4.1 | `6821b00e26fcb3fcea17b3e88b7adf4da8d5a2411b0a7bf8c28646f79828da95` |
| [MasterServer.Lib.Plc.ModbusRtu](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu/2.4.1) | 2.4.1 | `ef1d5117f9c66b9f75500cb0d6f1f05036d52048cd0ed1ee96cb14c6f47b3496` |
| [MasterServer.Lib.Plc.Mc](https://www.nuget.org/packages/MasterServer.Lib.Plc.Mc/2.4.1) | 2.4.1 | `9dc435ea0d1d5edc79a08161e39f4396f7babc71a3b1dce1e1a2e5aa0e75c216` |
| [MasterServer.Lib.Plc.S7Net](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net/2.4.1) | 2.4.1 | `2d6592888f0c23dd71bb23a1944554b50803672cb43b4b8a4d14c7fc332b69b1` |

## 2026-12-26 · PLC 2.4.0 与基础库 2.1.2

[PR #1](https://github.com/22Eric/MasterServer.Lib/pull/1) 合并到 [c59b946](https://github.com/22Eric/MasterServer.Lib/commit/c59b9465054ee20a3bb5beb9fca67abf5b74dd04) 后，[主分支检查](https://github.com/22Eric/MasterServer.Lib/actions/runs/51900031733)通过。使用 [Trusted Publishing](https://github.com/22Eric/MasterServer.Lib/actions/runs/51900213789) 发布 PLC 五包。基础库四包继续使用 [d833cd9](https://github.com/22Eric/MasterServer.Lib/commit/d833cd9bc3d2e2689ee79c22f1c6726186dad056) 的 2.1.2，摘要与上次一致。

- 建议将 PLC 核心和所用驱动一起升级至 2.4.0。原订阅接口和旧 XML 继续可用。多点订阅可按连接[启用自动分组并设置长度上限](PLC-04-GROUPING.md)。确认设备支持后可从 32 开始，单位随驱动而异。默认关闭，长度为零时沿用驱动上限。回退时先停止轮询，关闭分组后重新启动。
- 从 NuGet.org 下载九包，逐包用 `dotnet nuget verify --all` 验签并核对版本、来源提交和 XML，共 426 条文档。五个 PLC 正式包除新增的签名文件外，各文件内容均与发布工作流验证的产物一致。下表是签名后文件的摘要。
- 在 .NET SDK 8.0.428 下执行 `python -B eng/verify_plc.py --published-source <正式包目录>`。源码、隔离本地包和官方包测试列表一致，各通过 183 项、一次模拟采集和四种 XML 绑定。另用空缓存从 NuGet.org 还原依赖，四个驱动均验证了旧 XML 默认值和 README 的两行推荐配置。
- [500 点一小时测试](PLC-04-RC.md)使用 Modbus TCP 模拟器，连接限长为 16。未验证真实 PLC、物理串口、其他协议长稳、跨班次运行或旧版 .NET Framework。

| 包 | 稳定版 | 官方 nupkg 的 SHA-256 |
| --- | --- | --- |
| [MasterServer.Lib.Logging](https://www.nuget.org/packages/MasterServer.Lib.Logging/2.1.2) | 2.1.2 | `8397539c95b329634870df3387936ef19b4a51f92533cbde709b4bc104942d1e` |
| [MasterServer.Lib.Ioc](https://www.nuget.org/packages/MasterServer.Lib.Ioc/2.1.2) | 2.1.2 | `b9bc9a785c932f9e82ca52dc53fcd5b6ecf21ce81db769d32e327e6ba3ec9069` |
| [MasterServer.Lib.Logging.NLog](https://www.nuget.org/packages/MasterServer.Lib.Logging.NLog/2.1.2) | 2.1.2 | `9ca90388aea6b1cc831b2c793a148706a07f7252987e6aa03c41e5d1b4b8e706` |
| [MasterServer.Lib.Utils](https://www.nuget.org/packages/MasterServer.Lib.Utils/2.1.2) | 2.1.2 | `0a2cad3be3f56a09d92aa50af489f6eadaed414bc007a307d32a7904e08e1a13` |
| [MasterServer.Lib.Plc](https://www.nuget.org/packages/MasterServer.Lib.Plc/2.4.0) | 2.4.0 | `987ed57db96aec7effa1b7db0b77296ad3845514f30dd408823a36f0b3264b8a` |
| [MasterServer.Lib.Plc.Modbus](https://www.nuget.org/packages/MasterServer.Lib.Plc.Modbus/2.4.0) | 2.4.0 | `6a232ea7d40653be6f0e3dd069cbc4a112e8f790e58e9d9908ea9737d891c168` |
| [MasterServer.Lib.Plc.ModbusRtu](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu/2.4.0) | 2.4.0 | `78d907e57b9a636943ab8feb7e492a082c9e31bdd118af8cc491bcae37244ba9` |
| [MasterServer.Lib.Plc.Mc](https://www.nuget.org/packages/MasterServer.Lib.Plc.Mc/2.4.0) | 2.4.0 | `c02bc2713a6f46b0176904d779548c643dc8fc30ef6409c72e68eddef4bbb0c4` |
| [MasterServer.Lib.Plc.S7Net](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net/2.4.0) | 2.4.0 | `4cb255e06ed94f98ad8e1d9721d43a96f95911a818f408db76392049f0b1cc02` |

## 2026-12-25 · 基础库 2.1.2 与 PLC 2.3.0

九个包来自[同一提交 d833cd9](https://github.com/22Eric/MasterServer.Lib/commit/d833cd9bc3d2e2689ee79c22f1c6726186dad056)。[自动检查](https://github.com/22Eric/MasterServer.Lib/actions/runs/51736796920)通过后，使用 Trusted Publishing 先发布[基础库四包](https://github.com/22Eric/MasterServer.Lib/actions/runs/51736963953)。确认 NuGet.org 已提供四个正式包后，发布 [PLC 五包](https://github.com/22Eric/MasterServer.Lib/actions/runs/51738085765)。

- PLC 核心依赖 Logging 2.1.2。直接引用 Logging 的项目请检查版本锁定。核心与所用驱动建议统一到 2.3.0。新增 [XML 加载、配置校验和读取结果](../MasterServer.Lib.Plc/README.md)，保留旧调用方式，未新增废弃警告。
- 九包均含中文 XML 智能提示，共 424 条文档。已从 NuGet.org 下载正式包，检查签名、提交号、版本、依赖、README、许可和 XML 内容。下表摘要针对 NuGet.org 签名后的文件。
- 使用 `python -B eng/verify_plc.py --published-source <正式包目录>` 复验。源码、本地包和官方包各通过 129 项测试、一次模拟采集和四种 XML 配置。另在空缓存下从 NuGet.org 直接还原，12 个 README 独立示例运行通过，四种驱动同时验证了默认配置和 XML。未测试真实设备、物理串口、旧版 .NET Framework 或各 IDE 界面。

| 包 | 稳定版 | 官方 nupkg 的 SHA-256 |
| --- | --- | --- |
| [MasterServer.Lib.Logging](https://www.nuget.org/packages/MasterServer.Lib.Logging/2.1.2) | 2.1.2 | `8397539c95b329634870df3387936ef19b4a51f92533cbde709b4bc104942d1e` |
| [MasterServer.Lib.Ioc](https://www.nuget.org/packages/MasterServer.Lib.Ioc/2.1.2) | 2.1.2 | `b9bc9a785c932f9e82ca52dc53fcd5b6ecf21ce81db769d32e327e6ba3ec9069` |
| [MasterServer.Lib.Logging.NLog](https://www.nuget.org/packages/MasterServer.Lib.Logging.NLog/2.1.2) | 2.1.2 | `9ca90388aea6b1cc831b2c793a148706a07f7252987e6aa03c41e5d1b4b8e706` |
| [MasterServer.Lib.Utils](https://www.nuget.org/packages/MasterServer.Lib.Utils/2.1.2) | 2.1.2 | `0a2cad3be3f56a09d92aa50af489f6eadaed414bc007a307d32a7904e08e1a13` |
| [MasterServer.Lib.Plc](https://www.nuget.org/packages/MasterServer.Lib.Plc/2.3.0) | 2.3.0 | `aae3fb6123622004a8d2af7fac70756315051741421bf526edad527aebaf67ea` |
| [MasterServer.Lib.Plc.Modbus](https://www.nuget.org/packages/MasterServer.Lib.Plc.Modbus/2.3.0) | 2.3.0 | `2bf4a0898d2c8ef79118204e7c77a833e2c58845e70f1a09c9b9cc94936577aa` |
| [MasterServer.Lib.Plc.ModbusRtu](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu/2.3.0) | 2.3.0 | `41174ca94d760209994d4590b8b56cfafe39ff92fc01c7accbbd4978feb42c67` |
| [MasterServer.Lib.Plc.Mc](https://www.nuget.org/packages/MasterServer.Lib.Plc.Mc/2.3.0) | 2.3.0 | `48b5c0add5fbc6380f6dcc3eb46cca868fee3a61fb9be530bb539094ad65f099` |
| [MasterServer.Lib.Plc.S7Net](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net/2.3.0) | 2.3.0 | `ef503b70e2ef1edf8713b0e06256c6864872a1b350836864e1a767d4c7850bed` |

## 2026-12-24 · 基础库 2.1.1 与 PLC 2.2.1

复验本节版本请使用下方链接对应的旧源码和测试。

九个包通过 GitHub Actions Trusted Publishing 发布，来自同一[源码提交](https://github.com/22Eric/MasterServer.Lib/commit/6f268ca1b0ac8d908bf3a078e4b5d1c34cc9da0a)。查看[基础库发布](https://github.com/22Eric/MasterServer.Lib/actions/runs/51514716684)与 [PLC 发布](https://github.com/22Eric/MasterServer.Lib/actions/runs/51516130465)。

从 NuGet.org 下载正式包，核对 ID、版本、仓库提交、包说明和依赖。九包均通过 `dotnet nuget verify --all` 签名校验。使用 `python -B eng/verify_plc.py --published-source <官方包目录>` 验证项目引用、本地打包及正式包消费端。三轮各通过 112 项测试、一次模拟采样和四种 XML 配置，不含实际设备或旧宿主验证。

- [PLC](../MasterServer.Lib.Plc/README.md) 修复轮询缓存回退，提前校验无效数组。System.Reactive 保持 6.1.0。
- [MC](../MasterServer.Lib.Plc.Mc/README.md) 升至 McpX 0.13.0，直接调用旧 SDK 的应用须核对接口。
- [IoC](../MasterServer.Lib.Ioc/README.md) 升至 DynamicProxy 8.1.1。锁定依赖时核对 Autofac 9.3.5 与 Castle.Core 5.2.1。其余依赖见[第三方声明](../THIRD-PARTY-NOTICES.md)。

| 包 | 稳定版 | 官方 nupkg 的 SHA-256 |
| --- | --- | --- |
| [MasterServer.Lib.Plc](https://www.nuget.org/packages/MasterServer.Lib.Plc/2.2.1) | 2.2.1 | `3f93bff12ca4f6ff5ae6d4b3d166c4c8134c40eaa49faa004df350744394e6ab` |
| [MasterServer.Lib.Plc.Modbus](https://www.nuget.org/packages/MasterServer.Lib.Plc.Modbus/2.2.1) | 2.2.1 | `ab70bd8730bc7d12da986dbf9ccf69b7e3f15deeda68bc5b003b633459bb2014` |
| [MasterServer.Lib.Plc.ModbusRtu](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu/2.2.1) | 2.2.1 | `70162b9f923adcc75e5453d8c1ee5cebbc427daf9191a5baf63974e80e14bfbf` |
| [MasterServer.Lib.Plc.Mc](https://www.nuget.org/packages/MasterServer.Lib.Plc.Mc/2.2.1) | 2.2.1 | `f14e37447286a87ccd69084ae787d65a729bbac174c8aafb2a62f02e3a1678fa` |
| [MasterServer.Lib.Plc.S7Net](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net/2.2.1) | 2.2.1 | `a86d4b8a033095ed9466e5c34151b162e69433ca964ea6a7030298cb36cff37d` |
| [MasterServer.Lib.Logging](https://www.nuget.org/packages/MasterServer.Lib.Logging/2.1.1) | 2.1.1 | `44c387d5b61d746d1d949867031ad4d9fa6c5ee0705b12cd7ecbb3333ce82692` |
| [MasterServer.Lib.Ioc](https://www.nuget.org/packages/MasterServer.Lib.Ioc/2.1.1) | 2.1.1 | `3afe1537b5cc28813778595b950d5f6316037d9d47fa7ad73d020eff17180a28` |
| [MasterServer.Lib.Logging.NLog](https://www.nuget.org/packages/MasterServer.Lib.Logging.NLog/2.1.1) | 2.1.1 | `86e2fe240cf3376f288e3bf53eade09b1d91667af7a54e82ccf71491fa4a29cb` |
| [MasterServer.Lib.Utils](https://www.nuget.org/packages/MasterServer.Lib.Utils/2.1.1) | 2.1.1 | `ddb09e8b9d897d25b801f9034bace8fcef3fb8c57dc33f2c6b437633c1c6023c` |

## 历史基线 · 基础库 2.1.0 与 PLC 2.2.0

2026-12-23 从 NuGet.org 官方版本索引和包文件核对。以下九个包当时的稳定版均记录旧发布提交 `3dafddf7e362a175e5f39ae6e7c28d8361cc50ff`。本仓库采用独立提交历史，最初对照的维护基线为 `344ec9b`。旧提交号不会出现在本仓库的 Git 历史中。

| 包 | 稳定版 | 程序集目标 | 官方 nupkg 的 SHA-256 |
| --- | --- | --- | --- |
| [MasterServer.Lib.Ioc](https://www.nuget.org/packages/MasterServer.Lib.Ioc/2.1.0) | 2.1.0 | netstandard2.0 | `c2d650026a745561d9453a9aa203b12c45a82cc8aebc5d561176e9840cf05161` |
| [MasterServer.Lib.Logging](https://www.nuget.org/packages/MasterServer.Lib.Logging/2.1.0) | 2.1.0 | netstandard2.0 | `3a0caa725867a1de85f7884388102925872d17448bdc635c5e2b2893fec63858` |
| [MasterServer.Lib.Logging.NLog](https://www.nuget.org/packages/MasterServer.Lib.Logging.NLog/2.1.0) | 2.1.0 | netstandard2.0 | `348ec804303175b9d3565c303b9d1fae3bdceccc9ac1a738bc5291a062884ec7` |
| [MasterServer.Lib.Plc](https://www.nuget.org/packages/MasterServer.Lib.Plc/2.2.0) | 2.2.0 | netstandard2.0 | `03974e2cebe1426d5be90c8f46ac7bf33c81bfa186d2365d46ed95ce793cd1a6` |
| [MasterServer.Lib.Plc.Mc](https://www.nuget.org/packages/MasterServer.Lib.Plc.Mc/2.2.0) | 2.2.0 | netstandard2.0 | `7cac9f29fa695a1fe94b46a2f1203820447a36418a1396e7836be3b4ed014078` |
| [MasterServer.Lib.Plc.Modbus](https://www.nuget.org/packages/MasterServer.Lib.Plc.Modbus/2.2.0) | 2.2.0 | netstandard2.0 | `d1b2c0cb04337d2bfc0e39223d6bfdc2a84354a27188b05f705498eb537a40b7` |
| [MasterServer.Lib.Plc.ModbusRtu](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu/2.2.0) | 2.2.0 | netstandard2.0 | `2a639b911bed7b40aa3cf48cf54caa71c5433a80486e03637ea9ab3a5ff9363b` |
| [MasterServer.Lib.Plc.S7Net](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net/2.2.0) | 2.2.0 | netstandard2.0 | `be5dbd1acdd2d24943128ae2e79510d5a43e77f09029fbcec7c7436ebc7e1d23` |
| [MasterServer.Lib.Utils](https://www.nuget.org/packages/MasterServer.Lib.Utils/2.1.0) | 2.1.0 | netstandard2.1 | `92da248d24d4798dda5388d59118246dac2951dafc8b99ffca4eb57ef93052ae` |

[MasterServer.Lib.Plc.Opc 2.2.0](https://www.nuget.org/packages/MasterServer.Lib.Plc.Opc/2.2.0) 是单独的历史包，暂停发布。本仓库不含其实现，未纳入下列九包兼容性结论。

## 本次核对结果

- **源码**　用 [CheckSources](../eng/CheckSources/Program.cs) 读取官方包 DLL 的嵌入式 Portable PDB。九库共 58 个手写 C# 文件逐字节相同。比对不含 SDK 生成的程序集属性。
- **包契约**　包 ID、版本、作者、程序集路径、依赖分组及依赖版本与本次本地构建一致。九个重建 DLL 的文件字节均不同，未做逐指令比较或完整 API 二进制兼容性认证。
- **分发材料**　已发布清单只记录提交，缺少仓库 URL 和 license 字段。本地新包加入独立仓库链接、LICENSE 和第三方声明。迁移基线时七份 README 改用维护者链接，其中核心库还注明 OPC 状态，Logging 与 Plc.Mc 的包 README 当时保持一致。后续 [OS-09](OPEN-SOURCE-REVIEW.md) 统一了九份包 README 的维护者、版本及安全反馈入口，已纳入后续版本。
- **行为**　项目引用、本地重建包、官方已发布包三轮各通过相同的 88 项离线测试、模拟采样和四种 XML 绑定。没有验证真实设备或现场负载。测试命令见[贡献指南](../CONTRIBUTING.md)。

## 2026-12-24 源码差异（已纳入上述新版）

PLC-01、PLC-02 改变了轮询缓存提交和空数组绑定行为。MC 驱动将 McpX 0.6.0 升至 0.13.0，保留旧连接入口，见[迁移说明](../MasterServer.Lib.Plc.Mc/README.md)。基础库依赖版本见[第三方声明](../THIRD-PARTY-NOTICES.md)。以上初始比对结论仅适用于当时的提交。请在初始基线检出当时的测试来复验历史包，旧包不包含后续回归修复。

## 后续升级

保留现有包 ID，按修改范围选取未发布的新版本。不要将同名同版本的本地包当作已发布文件。升级前保存官方包及摘要，检查接口与实际依赖图，再用独立缓存验证消费端。后续发布按版本追加记录，保留本次初始对照。
