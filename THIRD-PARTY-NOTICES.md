# MasterServer.Lib 第三方声明

本项目沿用 AutomationLib 中采用 MIT 的代码。原作者署名为 `Copyright (c) 2024 xingbinggong`，后续修改署名为 `Copyright (c) 2025-2026 dengjianhua (modifications)`。完整条款见随附的 [LICENSE](LICENSE)。本声明适用于下表所列九个库，未覆盖其他驱动、旧版工具或历史二进制文件。

PLC-06 点位状态、读回比较及 2.5.1 的数组写入快照由核心库和现有驱动实现，沿用下表所列 SDK，未引入第三方源码或新依赖。

每个候选包只提供本库的程序集，源文件嵌入 DLL 的 Portable PDB。可在支持嵌入源码的 .NET 调试器中查看。表内组件由 NuGet 按依赖关系还原，各自适用其许可。包名省略 `MasterServer.Lib.` 前缀。作者与版本取自直接依赖的清单，许可缺失处另列上游依据。

| 使用方 | 直接依赖与版本 | 作者或版权方 | 许可依据 |
| --- | --- | --- | --- |
| Ioc | [Autofac.Extensions.DependencyInjection 11.0.3](https://www.nuget.org/packages/Autofac.Extensions.DependencyInjection/11.0.3)、[Autofac.Extras.DynamicProxy 8.1.1](https://www.nuget.org/packages/Autofac.Extras.DynamicProxy/8.1.1) | Autofac Contributors | MIT |
| Ioc | [Microsoft.Extensions.DependencyInjection 10.0.16](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection/10.0.16) | Microsoft Corporation | MIT |
| Logging | [Microsoft.Extensions.Logging.Abstractions 10.0.16](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Abstractions/10.0.16) | Microsoft Corporation | MIT |
| Logging.NLog | [NLog.Extensions.Logging 6.1.4](https://www.nuget.org/packages/NLog.Extensions.Logging/6.1.4) | NLog Project、Julian Verdurmen | BSD-2-Clause |
| Logging.NLog | [Microsoft.Extensions.DependencyInjection.Abstractions 10.0.16](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions/10.0.16) | Microsoft Corporation | MIT |
| Plc | [System.Reactive 6.1.0](https://www.nuget.org/packages/System.Reactive/6.1.0) | .NET Foundation and Contributors | MIT |
| Plc.Mc | [System.Text.Encoding.CodePages 8.0.0](https://www.nuget.org/packages/System.Text.Encoding.CodePages/8.0.0) | Microsoft Corporation | MIT |
| Plc.Mc | [McpX 0.13.0](https://www.nuget.org/packages/McpX/0.13.0) | Yudai Kitamura | MIT |
| Plc.Modbus | [NModbus 3.0.83](https://www.nuget.org/packages/NModbus/3.0.83) | Dmitry Turin、Rich Quackenbush、Jesse Beard | 包内 LICENSE.txt，MIT |
| Plc.ModbusRtu | [NModbus.Serial 3.0.83](https://www.nuget.org/packages/NModbus.Serial/3.0.83) | 同上 | 包清单未声明，参见[关联提交的 MIT 许可](https://github.com/NModbus/NModbus/tree/d96e7707a08cebe7f436087e7d575c930963d91a) |
| Plc.S7Net | [S7netplus 0.20.0](https://www.nuget.org/packages/S7netplus/0.20.0) | Derek Heiser、Michele Cattafesta、Michael Croes、Raphael Schlameuß | 包清单未声明，[上游项目](https://github.com/S7NetPlus/s7netplus)标注 MIT |
| Utils | [Newtonsoft.Json 13.0.4](https://www.nuget.org/packages/Newtonsoft.Json/13.0.4) | James Newton-King | MIT |
| Utils | [BCrypt.Net-Next 4.2.1](https://www.nuget.org/packages/BCrypt.Net-Next/4.2.1) | Chris McKee、Ryan D. Emerl、Damien Miller | MIT |

若将第三方 DLL 或源码一起交付，请按实际还原版本核对直接与传递依赖的许可及所需声明。测试工具和最终应用自行引入的组件不在本表范围内。

PLC 2.4.0 的分组采集沿用表中的协议 SDK 和 System.Reactive。调度设计参考 [ThingsGateway 的读取周期安排](https://github.com/ThingsGateway/ThingsGateway/blob/b9c92a5ca22913a074e5d3f01adec88c7fd7389a/src/ThingsGateway.Gateway.Application/Driver/Collect/CollectBase.cs#L234-L250)，实现由本项目独立编写，未引入该项目的源码或依赖。
