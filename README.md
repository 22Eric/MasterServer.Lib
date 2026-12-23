# MasterServer.Lib

MasterServer.Lib 是一组用于 .NET 自动化应用的类库。本仓库是九个包的主维护仓库，包含 PLC 点位与轮询、四种协议驱动、依赖注入、日志和工具库。

**当前发布基线**　PLC 2.2.0，基础库 2.1.0。仓库迁移和示例改进尚未发布。详见 [NuGet 版本对照](docs/NUGET-BASELINE.md)。

## 快速开始

使用 Visual Studio 打开 [MasterServer.Lib.sln](MasterServer.Lib.sln)，或安装 .NET 8 SDK 和运行时后在仓库根目录执行以下命令。首次还原需要可用的 NuGet 源。

```bash
dotnet run --project samples/PlcSimulation
dotnet run --project samples/PlcConfig -- S7Net
```

第一条命令展示读取 1、模拟超时和恢复到 3。第二条加载 S7 点位和数组。两者均不连接设备。其他协议、运行方式和使用正式 NuGet 包的方法见[示例指南](samples/README.md)。

## 使用指南

- 从[核心库的模拟计数器](MasterServer.Lib.Plc/README.md)开始，了解点位配置、采样和停止轮询。
- 按设备选择 [Modbus TCP](MasterServer.Lib.Plc.Modbus/README.md)、[Modbus RTU](MasterServer.Lib.Plc.ModbusRtu/README.md)、[三菱 MC](MasterServer.Lib.Plc.Mc/README.md) 或 [西门子 S7](MasterServer.Lib.Plc.S7Net/README.md)。接入现场前请在隔离环境中验证地址和写入范围。
- [依赖注入](MasterServer.Lib.Ioc/README.md)、[日志抽象](MasterServer.Lib.Logging/README.md)、[NLog](MasterServer.Lib.Logging.NLog/README.md) 和[工具库](MasterServer.Lib.Utils/README.md)可独立使用。

各指南中的安装命令指向已发布版本。这里不包含 OPC 驱动、现场配置、旧浏览器。

## 开发与维护

- [架构与维护计划](ARCHITECTURE.md)记录依赖关系、已知问题与后续验收标准。
- [贡献与验证指南](CONTRIBUTING.md)说明如何运行解决方案、测试源码和隔离的 NuGet 包。当前工作流只做验证，不发布。
- PLC 核心库与驱动面向 .NET Standard 2.0，基础库中 Utils 面向 .NET Standard 2.1，其余面向 .NET Standard 2.0。

原作者 xingbinggong，后续修改 dengjianhua。参见 [MIT 全文](LICENSE)与[第三方声明](THIRD-PARTY-NOTICES.md)。
