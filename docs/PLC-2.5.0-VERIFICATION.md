# PLC 2.5.0 综合稳定性验收

2026-12-30，Windows，.NET SDK 8.0.428，Release。验证 [PLC-04 模板](PLC-04-XML.md)与 [PLC-06 点位状态](../MasterServer.Lib.Plc/README.md#点位状态与读回)一起使用时的行为。测试只用本机回环、模拟数据和内存串口。

## 500 点混合采集与两路写入

[模拟从站](../MasterServer.Lib.Plc.Tests/Acquisition/ModbusFieldDevice.cs)按预设地址和长度响应，拒绝跨越地址空洞的请求。对[六种数据类型](PLC-04-FIELD.md)启用分组并限长 32。每轮分别等待 100、300、1000 ms，三档各采一轮需要 5、11、15 次读取。两个写入者共用该会话，各自写入不同地址并独立读回。启用应答抖动，连续计时 300 秒，另有预热和收尾。

- [逐点检查](../MasterServer.Lib.Plc.Tests/Acquisition/ModbusFieldTable.cs)在下一次样本通知中核对上轮已提交的缓存、质量、成功读数和时间戳。断线不刷新最近成功时间，用指定时刻检查满一秒的过期边界。另由[四驱动测试](../MasterServer.Lib.Plc.Tests/Acquisition/PointStateTests.cs)验证同值恢复。
- [写入检查](../MasterServer.Lib.Plc.Tests/Acquisition/ModbusFieldTests.cs)要求成功请求先进入 Pending，首次有效读回后匹配该写入值与读取时间。模拟断线发生在从站执行命令前，丢应答另有独立用例。实际设备动作需由应用核实。

| 采集档 | 点数 | 成功样本 | 正常连续刷新间隔 P50 / P95 / P99（ms） |
| --- | ---: | ---: | ---: |
| 快 | 100 | 115280 | 252 / 374 / 410 |
| 中 | 160 | 72000 | 666 / 826 / 882 |
| 慢 | 240 | 46560 | 1568 / 1741 / 1807 |

计数包含预热与收尾。两次模拟断线分别持续 1654.0、1650.2 ms。离线期间累计 5672 个失败样本，重新开放后分别用 1057.3、827.7 ms 完成全表恢复。全部 1000 次逐点状态恢复均已核对，无计划外质量下降。

两路写入分别成功 728、372 次，与从站执行次数一致，各有 2 次因断线中断。共 1104 次独立读回，含 4 次中断后核对原值。成功写入从排队至读回 P95 分别为 126、127 ms。停止后活动连接、轮询组及排队操作均为 0。停止回收后测试进程有 398 个句柄、23 个线程、托管堆 2.4 MiB。另用单点连续断线重连 1000 次，每次恢复后只有一个活动连接。短时资源观测无法排除跨班次泄漏。

## 回归与兼容性

- 方案构建零警告、零错误，发布脚本测试 3 项。项目引用和隔离 NuGet 各 221 项，测试列表一致，模拟计数器和四种 XML 均通过。进程可见逻辑处理器分别设为 1、4、20，各复测采集、缓存和轮询 94 项。
- 用 2.4.1 正式包编译旧客户端测试，随后只替换五个 PLC 程序集及配套 XML 文档，无需重新编译，196 项通过。20 份配置分别由新旧版本保存、交叉读取并回存，点位与分组设置一致。
- [严格编译](PLC-API-COMPATIBILITY.md)与外部派生类示例通过。对照五包导出类型中公开、受保护和 protected internal 的方法及构造函数，含访问器，旧版 358 条签名记录均在候选版 372 条中。没有新增废弃警告。

## 复测

```bash
dotnet build MasterServer.Lib.sln -c Release
dotnet test MasterServer.Lib.sln -c Release --no-build
python -B -m unittest discover -s eng
python -B eng/verify_plc.py
dotnet test MasterServer.Lib.Plc.Tests -c Release --no-build --filter "FullyQualifiedName~TemplateLimitKeepsStateAndReadbackAcrossOutages|FullyQualifiedName~RepeatedDisconnectsKeepTheLastValueAndReopenOnlyOneSession" --logger "console;verbosity=detailed" --environment PLC_TEMPLATE_SECONDS=300 --environment PLC_RECONNECT_CYCLES=1000
```

这轮计时只覆盖 Modbus TCP 本机模拟。未测试真实设备、物理串口、MC UDP、ASCII、远程口令、跨班次弱网、现场业务时限或旧版 .NET Framework 宿主。刷新间隔还包括排队、通信和同步回调，现场应按实际点表与时限单独验收。
