# NuGet 发布基线与迁移差异

2026-12-23 从 NuGet.org 官方版本索引和包文件核对。以下九个包的最后稳定版均记录旧发布提交 `3dafddf7e362a175e5f39ae6e7c28d8361cc50ff`。本仓库采用独立提交历史，最初对照的维护基线为 `344ec9b`。旧提交号不会出现在本仓库的 Git 历史中。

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
- **分发材料**　已发布清单只记录提交，缺少仓库 URL 和 license 字段。本地新包加入独立仓库链接、LICENSE 和第三方声明。迁移基线时七份 README 改用维护者链接，其中核心库还注明 OPC 状态，Logging 与 Plc.Mc 的包 README 当时保持一致。后续 [OS-09](OPEN-SOURCE-REVIEW.md) 统一了九份包 README 的维护者、版本及安全反馈入口，尚未发布。
- **行为**　项目引用、本地重建包、官方已发布包三轮各通过相同的 88 项离线测试、模拟采样和四种 XML 绑定。没有验证真实设备或现场负载。测试命令见[贡献指南](../CONTRIBUTING.md)。

## 2026-12-24 源码差异（未发布）

PLC-01、PLC-02 改变了轮询缓存提交和空数组绑定行为。MC 驱动将 McpX 0.6.0 升至 0.13.0，保留旧连接入口，见[迁移说明](../MasterServer.Lib.Plc.Mc/README.md)。基础库依赖版本见[第三方声明](../THIRD-PARTY-NOTICES.md)。以上初始比对结论仅适用于当时的提交。请在初始基线检出当时的测试来复验历史包，旧包不包含后续回归修复。

## 后续升级

保留现有包 ID，按修改范围选取未发布的新版本。不要将同名同版本的本地包当作已发布文件。升级前保存官方包及摘要，检查接口与实际依赖图，再用独立缓存验证消费端。后续发布按版本追加记录，保留本次初始对照。
