# MasterServer.Lib

MasterServer.Lib 是一组用于 .NET 自动化应用的类库。本仓库是九个包的主维护仓库，包含 PLC 点位与轮询、四种协议驱动、依赖注入、日志和工具库。

**当前稳定版**　PLC 2.5.0，基础库 2.1.2。九个包均附带中文 XML 智能提示。查看[各包版本和校验值](docs/NUGET-BASELINE.md)。

**源码候选版 PLC 2.5.1，尚未发布。** 修复数组首次读回、旧驱动缓存来源、Modbus 站号核对和数组写入快照问题。API 与 XML 保持兼容，详见[维护记录](ARCHITECTURE.md#plc-06-点位状态修复251)。

**PLC 2.5.0**　用 [`GetState()` 和 `GetStates()`](MasterServer.Lib.Plc/README.md#点位状态与读回) 区分缓存、最近成功读取、轮询质量和写后首次读回。新建模板显式启用分组并限长 32。已有代码与 XML 的缺省值不变。见[综合稳定性验收](docs/PLC-2.5.0-VERIFICATION.md)。

**PLC 2.4.1** 修复 MC 字符串和 D/M 地址边界、隔离分组回调上下文，并提供读取结束时间。升级前请核对 MC 字符串独占的字数，详见[维护记录](ARCHITECTURE.md)。

**PLC 2.4.0 新增自动分组轮询。** 四个驱动均可按连接合并相邻点位，限制每次合并读取的长度。已有单点和数组继续使用 `StartPolling` 和原订阅接口。参见[接入示例](docs/PLC-04-GROUPING.md)与[并发写入及一小时模拟验证](docs/PLC-04-RC.md)。

使用 [PlcConfig](samples/PlcConfig/Program.cs) 一步加载并绑定 XML，用 `Validate()` 定位配置错误，用 `ReadResult()` 区分有效的零值与读取失败。原有读写方式继续可用。详见[入口选择建议](MasterServer.Lib.Plc/README.md#在编辑器里选择-api)和[各驱动读写对照](MasterServer.Lib.Plc/README.md#读写结果对照)。

## 多点订阅与模板默认值

[四种新建模板](samples/PlcConfig/config)已显式开启自动分组，合并长度上限为 32。直接构造连接和旧 XML 的缺省值仍为 `false / 0`。升级无需重写已有文件，详见[按连接迁移与回退](docs/PLC-04-XML.md)。

如需为已绑定的单连接配置 `line` 开启分组，先确认设备允许整段读取，再在首次 `StartPolling` 前设置。

```csharp
var connection = line.Connection[0];
connection.AutoGroupPolling = true;
connection.MaxPollingGroupLength = 32;
```

Modbus 按寄存器或线圈计，S7 按字节计，MC 按字或位计。零表示沿用驱动上限。单个超长数组需自行拆分。

## 快速开始

使用 Visual Studio 打开 [MasterServer.Lib.sln](MasterServer.Lib.sln)，或安装 .NET 8 SDK 和运行时后在仓库根目录执行以下命令。首次还原需要可用的 NuGet 源。

```bash
dotnet run --project samples/PlcSimulation
dotnet run --project samples/PlcConfig -- S7Net
```

第一条命令展示读取 1、模拟超时和恢复到 3。第二条加载 S7 点位和数组。两者均不连接设备。其他协议、运行方式和使用正式 NuGet 包的方法见[示例指南](samples/README.md)。

## 使用指南

- 从[核心库的模拟计数器](MasterServer.Lib.Plc/README.md)开始，了解点位配置、采样和停止轮询。
- 从 2.4.1 升级前，可按[PLC 接口兼容与迁移指南](docs/PLC-API-COMPATIBILITY.md)核对同步读取、MC 客户端和 Modbus 转换器。
- 按设备选择 [Modbus TCP](MasterServer.Lib.Plc.Modbus/README.md)、[Modbus RTU](MasterServer.Lib.Plc.ModbusRtu/README.md)、[三菱 MC](MasterServer.Lib.Plc.Mc/README.md) 或 [西门子 S7](MasterServer.Lib.Plc.S7Net/README.md)。接入现场前请在隔离环境中验证地址和写入范围。
- [依赖注入](MasterServer.Lib.Ioc/README.md)、[日志抽象](MasterServer.Lib.Logging/README.md)、[NLog](MasterServer.Lib.Logging.NLog/README.md) 和[工具库](MasterServer.Lib.Utils/README.md)可独立使用。

## 维护范围

下表列出本仓库维护的九个包。点击包名查看 NuGet 稳定版，点击用途打开使用指南。源码主分支可能包含未发布的改动。

| NuGet 包 | 发布版本 | 使用指南 |
| --- | --- | --- |
| [MasterServer.Lib.Plc](https://www.nuget.org/packages/MasterServer.Lib.Plc/2.5.0) | 2.5.0 | [点位、连接与轮询](MasterServer.Lib.Plc/README.md) |
| [MasterServer.Lib.Plc.Modbus](https://www.nuget.org/packages/MasterServer.Lib.Plc.Modbus/2.5.0) | 2.5.0 | [Modbus TCP](MasterServer.Lib.Plc.Modbus/README.md) |
| [MasterServer.Lib.Plc.ModbusRtu](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu/2.5.0) | 2.5.0 | [Modbus RTU](MasterServer.Lib.Plc.ModbusRtu/README.md) |
| [MasterServer.Lib.Plc.Mc](https://www.nuget.org/packages/MasterServer.Lib.Plc.Mc/2.5.0) | 2.5.0 | [三菱 MC](MasterServer.Lib.Plc.Mc/README.md) |
| [MasterServer.Lib.Plc.S7Net](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net/2.5.0) | 2.5.0 | [西门子 S7](MasterServer.Lib.Plc.S7Net/README.md) |
| [MasterServer.Lib.Ioc](https://www.nuget.org/packages/MasterServer.Lib.Ioc/2.1.2) | 2.1.2 | [依赖注入](MasterServer.Lib.Ioc/README.md) |
| [MasterServer.Lib.Logging](https://www.nuget.org/packages/MasterServer.Lib.Logging/2.1.2) | 2.1.2 | [日志抽象](MasterServer.Lib.Logging/README.md) |
| [MasterServer.Lib.Logging.NLog](https://www.nuget.org/packages/MasterServer.Lib.Logging.NLog/2.1.2) | 2.1.2 | [NLog 集成](MasterServer.Lib.Logging.NLog/README.md) |
| [MasterServer.Lib.Utils](https://www.nuget.org/packages/MasterServer.Lib.Utils/2.1.2) | 2.1.2 | [工具方法](MasterServer.Lib.Utils/README.md) |

[MasterServer.Lib.Plc.Opc 2.2.0](https://www.nuget.org/packages/MasterServer.Lib.Plc.Opc/2.2.0) 是暂停发布的历史包，不在上述维护范围内。本仓库不提供 OPC 实现、旧浏览器或现场部署配置。

## 获取帮助和反馈

- 使用问题请先查看[离线示例](samples/README.md)。可访问仓库的用户可通过 [Issue 表单](https://github.com/22Eric/MasterServer.Lib/issues/new/choose) 报告缺陷或提出建议。
- 安全问题请按[安全报告指南](SECURITY.md)私下报告。无法访问 GitHub 时可从对应包页面选择 **Contact owners** 联系包所有者。
- 项目由 [dengjianhua](https://github.com/22Eric) 个人维护，按可用时间处理。优先处理安全、数据正确性和兼容性问题，没有固定发版周期或现场支持承诺。

## 开发与维护

本项目按 [MIT 许可证](LICENSE) 开源。适用范围、验证依据和限制见[开源验收记录](docs/OPEN-SOURCE-REVIEW.md)。

- [架构与维护计划](ARCHITECTURE.md)记录依赖关系、已知问题与后续验收标准。
- [S7 采集基线](docs/PLC-04-BASELINE.md)说明如何在本机比较单点、连续数组与 SDK 批读，观察刷新周期和写入等待。
- [500 点订阅评估](docs/PLC-04-SUBSCRIPTIONS.md)比较 Modbus TCP 的不同轮询组数，并说明 S7、MC、Modbus RTU 的适用范围。
- [500 点混合采集](docs/PLC-04-FIELD.md)用 Modbus TCP 模拟器比较两种地址分布，测量快、中、慢三档的实际刷新、并发写入和断线恢复。
- [贡献与验证指南](CONTRIBUTING.md)说明如何运行解决方案、测试源码和隔离的 NuGet 包。手动工作流默认仅验证，正式发布需另选发布模式并指定版本。
- PLC 核心库与驱动面向 .NET Standard 2.0，基础库中 Utils 面向 .NET Standard 2.1，其余面向 .NET Standard 2.0。

原作者 xingbinggong，后续修改 dengjianhua。参见 [MIT 全文](LICENSE)与[第三方声明](THIRD-PARTY-NOTICES.md)。
