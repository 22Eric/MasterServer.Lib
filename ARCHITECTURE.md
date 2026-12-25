# 架构与维护计划

本仓库负责九个库。发布基线与当前源码的关系见 [NuGet 对照](docs/NUGET-BASELINE.md)。现有 API 兼容性、点位数据质量和可复现的离线测试优先。

## 依赖方向

- `Plc` 持有配置、点位、数组、会话和轮询实现，引用 `Logging`。`Mc`、`Modbus`、`S7Net` 依赖核心库。`ModbusRtu` 复用 `Modbus` 的数据转换和读写逻辑。
- `Logging` 提供日志抽象，`Logging.NLog` 接入 NLog。`Ioc` 使用日志抽象。`Utils` 独立。PLC 应用可直接使用协议库，无需引入容器。
- 模块通过 `Installer.Install` 注册 XML 子类型。反序列化后调用 `InitializeArrayNodes` 绑定配置。多设备需要唯一连接 ID 和明确的点位归属。`ConnectInfo` 持有会话，`ConnectionSession` 协调操作和关闭。
- 轮询通过 `Samples` 提供时间、结果及错误。业务代码应区分最近成功值与本轮质量。退出时等待 `StopAsync`，再释放宿主资源。参见[模拟示例](samples/PlcSimulation/Program.cs)。

## PLC 2.3.0 候选版（未发布）

`PlcConfig` 使用现有注册表并按配置类型及已注册类型快照缓存 XML 序列化器。默认在绑定前执行只读校验。核心库检查结构与连接归属，驱动按现有地址规则和 SDK 能力检查参数。校验不访问现场，XML 解析错误仍单独抛出。既有绑定路径不会自动启用完整检查。

`ReadResult` 复用 `ReadChecked` 与原缓存提交机制，区分绑定、配置、可识别超时和其他通信错误。它不替代轮询质量、设备确认或写入语义。第三方驱动若吞掉读异常，需在 `ReadChecked` 中报告失败。

## MC 驱动边界（2.2.1）

MC 连接仍由配置持有，单点和数组通过同一个会话串行访问。新调用优先使用点位 API，显式预连接用 `EnsureConnected`，读取规范化帧名称用 `GetRequestFrameName`。为旧程序保留 `Connect` 与 `ResolveRequestFrame` 的 SDK 返回类型，详见[迁移说明](MasterServer.Lib.Plc.Mc/README.md)。新增公开入口避免返回客户端、协议枚举或由调用方管理的连接句柄。

## IoC 动态代理

Ioc 通过 NuGet 引入 Autofac.Extras.DynamicProxy 8.1.1。扫描和作用域 API 保持不变，拦截器由应用在组装容器时显式注册。每次重启重新注册。见[接口代理示例](MasterServer.Lib.Ioc/README.md#可选的动态代理)。锁定依赖的宿主需核对 Autofac 9.3.5 和 Castle.Core 5.2.1，PLC 仍使用 System.Reactive 6.1.0。

## 后续工作

| 编号 | 状态与现象 | 下次改动的验收重点 |
| --- | --- | --- |
| PLC-01 | 已发布 2.2.1 | 轮询在开始读取前取得顺序号，按点位提交。较新的手动读数和赋值优先，通知仍传递原始采样值 |
| PLC-02 | 已发布 2.2.1 | 绑定时拒绝缺失、空列表及 null 子项，报告属性路径。允许省略可选数组，保留无地址展示子项 |
| PLC-03 | 2.3.0 候选 | Validate 汇总配置路径和原因，检查连接、驱动参数、地址范围和数组重名。保留展示子项及显式连接 |
| PLC-04 | 待测，独立轮询可能让单设备请求排队 | 对照 [ThingsGateway](https://github.com/ThingsGateway/ThingsGateway) 的分组读取思路，先测现有 SDK 的周期达成率、尾延迟和写入等待 |
| PLC-05 | 2.3.0 候选 | 单点与数组新增 ReadResult，保留旧返回和异常语义。见[驱动对照](MasterServer.Lib.Plc/README.md#读写结果对照) |
| PLC-06 | 缓存来源与新鲜度不足 | 区分读、写和最近采样，覆盖同值恢复和过期 |
| PLC-07 | 2.3.0 候选 | [四种 XML 示例](samples/README.md)使用 PlcConfig 加载。允许手工注册和仅执行旧绑定检查 |
| PLC-08 | 暂缓重构 | 有具体场景后再验证独立驱动扩展、多宿主隔离和兼容成本 |

## 维护记录

后续提交按日期追加兼容性影响、测试依据、未验证项和发布状态。

| 日期 | 状态 | 变化与验证 |
| --- | --- | --- |
| 2026-12-25 | PLC-03、PLC-05、PLC-07，2.3.0 候选，未发布 | 新增 XML 加载、离线校验与单点及数组读取结果，保留原入口和 XML 格式。Release 构建通过，源码和隔离包各 126 项测试、模拟采样和四种 XML 通过。MC 在本机 TCP 完成 XML 加载、首读零值与关闭。在 .NET 8 用 2.2.1 编译旧测试后仅替换五个 PLC DLL，112 项通过。未验证真实设备、串口及旧宿主。 |
| 2026-12-24 | 发布验证修复 | 工作流改用 DISPATCH_VERSION，避免 MSBuild 用单组版本覆盖九库。首次上传在依赖图检查处被阻止，未上传包。 |
| 2026-12-24 | 已发布 | 基础库 2.1.1 与 PLC 2.2.1，保留 System.Reactive 6.1.0。源码、候选包与[官方包](docs/NUGET-BASELINE.md)各 112 项测试通过。下方状态按各次提交时记录。 |
| 2026-12-24 | IoC 代理依赖升级 | 公开方法不变，新增接口与类拦截、异常传播、作用域释放及重启测试。源码和隔离包各 112 项、一次模拟与四种配置通过。旧版 Ioc 2.1.0 示例在 .NET 8 替换程序集后通过，未实测旧版 .NET Framework 宿主。 |
| 2026-12-24 | PLC-08 局部改进，未发布 | McpX 0.13.0，原入口保留。官方 2.2.0 调用方在 .NET 8 不重编译复测帧解析与会话复用通过。双模式各 109 项测试、模拟采样及四种 XML 通过。MC 覆盖本机 TCP 二进制 3E/4E，未测实机、UDP、ASCII、远程口令。 |
| 2026-12-24 | PLC-01、PLC-02 与依赖更新，未发布 | API 签名及 XML 结构不变。无效数组提前抛出 InvalidOperationException。基础库依赖见[声明](THIRD-PARTY-NOTICES.md)。源码和隔离包各通过 99 项测试、一次模拟采样、四种 XML 配置。未测真实设备、现场吞吐和旧宿主。 |
| 2026-12-23 | 发布流程更新，未发包 | [手动工作流](.github/workflows/publish-nuget.yml)分离测试、身份验证及上传。发布仅限受保护的 main 和 nuget 环境，九包 API 和版本不变 |
| 2026-12-23 | 首次开源验收 | [验收记录](docs/OPEN-SOURCE-REVIEW.md)覆盖历史、许可、权限、依赖及三种消费模式。九库运行时 API 和 NuGet 版本不变 |
| 2026-12-23 | 未发布 · OS-09 | 完成[开源审查 P2](docs/OPEN-SOURCE-REVIEW.md)，统一九包入口、个人维护范围和反馈流程。无 API 变更，发布基线不变 |
| 2026-12-23 | 未发布 | 转入独立主维护仓库。补齐解决方案和两种离线示例。九库源码与已发布包核对见[基线记录](docs/NUGET-BASELINE.md)。没有连接真实设备 |
