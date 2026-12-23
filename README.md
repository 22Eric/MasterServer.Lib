# MasterServer.Lib

一组 .NET 自动化类库。本地候选源码包含九个库，保留了 AutomationLib 的原始署名。这个快照用于复核和离线测试，未发布新版本。

## 运行

安装 .NET 8 SDK 后，在根目录执行以下命令。首次还原需要可用的 NuGet 源。测试使用模拟数据、临时文件和本机回环，无需连接 PLC。

```bash
dotnet test MasterServer.Lib.Plc.Tests -c Release
```

## 使用指南

- 从[核心库的模拟计数器](MasterServer.Lib.Plc/README.md)开始，了解点位配置、采样和停止轮询。
- 按设备选择 [Modbus TCP](MasterServer.Lib.Plc.Modbus/README.md)、[Modbus RTU](MasterServer.Lib.Plc.ModbusRtu/README.md)、[三菱 MC](MasterServer.Lib.Plc.Mc/README.md) 或 [西门子 S7](MasterServer.Lib.Plc.S7Net/README.md)。接入现场前请在隔离环境中验证地址和写入范围。
- [依赖注入](MasterServer.Lib.Ioc/README.md)、[日志抽象](MasterServer.Lib.Logging/README.md)、[NLog](MasterServer.Lib.Logging.NLog/README.md) 和[工具库](MasterServer.Lib.Utils/README.md)可独立使用。

各指南中的安装命令指向已发布版本。这里不包含 OPC 驱动、现场配置、旧浏览器和发布工作流。

原作者 xingbinggong，后续修改 dengjianhua。参见 [MIT 全文](LICENSE)与[第三方声明](THIRD-PARTY-NOTICES.md)。
