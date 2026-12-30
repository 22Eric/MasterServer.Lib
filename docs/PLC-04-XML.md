# PLC-04 · 旧 XML 兼容与按连接迁移

**PLC 2.5.0** [S7Net](../samples/PlcConfig/config/S7Net.xml)、[MC](../samples/PlcConfig/config/Mc.xml)、[Modbus TCP](../samples/PlcConfig/config/Modbus.xml) 和 [Modbus RTU](../samples/PlcConfig/config/ModbusRtu.xml) 的新建模板与对应驱动的 C# 示例都明确设置 `true / 32`。2.4.1 已支持这两个字段。原 XML、直接调用 `new` 的代码和原保存工具继续使用 2.4.x 的缺省规则。

升级已有项目时请保留部署中的 XML。用新模板覆盖旧文件会启用分组，并改变同一连接的读写排队方式。可用[离线示例](../samples/README.md#绑定驱动-xml)查看实际加载的开关和限长。

## 为什么不能从缺失字段推断用户意图

[ConnectInfo](../MasterServer.Lib.Plc/ConnectInfo.cs) 的开关直接控制会话排队。旧版 `XmlSerializer` 保存时省略 `false` 和 `0`。从未设置、主动关闭以及显式写零后重新保存，均可能得到相同的 XML。文件时间、其他点位和已安装的包版本都不能补回这些信息。

例如，下面的连接已经开启分组，长度沿用驱动上限。升级时补入 32 会改变分段方式。反过来，如果新保存器把 `true / 32` 当作可省略值，2.4.1 回读时会关闭分组。

```xml
<Connection xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:type="ModbusConnectInfo">
  <Id>line1</Id>
  <Address>127.0.0.1</Address>
  <Port>502</Port>
  <SlaveId>1</SlaveId>
  <AutoGroupPolling>true</AutoGroupPolling>
</Connection>
```

## 读取和保存约定

对每个 `Connection` 独立解析两个元素。下表中的长度是配置值，实际分组还受驱动上限约束。

| AutoGroupPolling | MaxPollingGroupLength | 有效值 | 运行效果 |
| --- | --- | --- | --- |
| 缺失 | 缺失 | `false / 0` | 独立轮询，沿用原会话互斥方式 |
| 缺失 | 17 | `false / 17` | 保留长度，单独填写长度不启用分组 |
| false | 32 | `false / 32` | 明确关闭，保留长度供再次启用 |
| true | 缺失或 0 | `true / 0` | 启用分组，沿用驱动上限 |
| true | 17 | `true / 17` | 启用分组，保留自定义上限 |
| true | 32 | `true / 32` | 新模板默认值，2.4.1 也能读取 |

- 开关缺失按 `false`，长度缺失按 `0`。显式值优先，长度范围为 0 至 65535。非法布尔值、负数和溢出走原 XML 反序列化错误路径，关闭完整校验也不能将其当作缺失。
- 保留两个属性的类型、XML 元素名、构造初值和 `DefaultValue`。保存后保证**有效值一致**，不承诺保留显式默认值的文本形式。加载时不改写文件，不把缺失或零值替换为 32。
- [PlcConfig.LoadFile 和 Load](../MasterServer.Lib.Plc/PlcConfig.cs)、手工 `XmlSerializer` 加载并绑定、直接构造连接共用同一规则。只在 `Load` 中补值会遗漏手工反序列化。只增加 `Specified` 标志也无法还原已经被旧工具省略的值。
- 只有新模板和示例显式指定这两个值。未引入版本字段、全局开关或新 API。

## 新建、迁移和回退

新建多点连接时，在设备允许的范围内明确配置两项。C# 对象初始化器和 XML 模板使用相同的值。现有文件无需批量转换。

```xml
<AutoGroupPolling>true</AutoGroupPolling>
<MaxPollingGroupLength>32</MaxPollingGroupLength>
```

1. 备份原文件。记录各连接的 `Id`、协议、两个有效值及点位归属。多连接按唯一、区分大小写的 `Id` 定位。先核对可读区、地址空洞、单次长度和读写时限。
2. 在副本中只替换目标 `Connection` 下的对应元素，缺失时添加。避免追加重复字段。保留其他连接、命名空间、注释和扩展内容。不要把整个配置对象重新序列化作为通用文件迁移工具。
3. 使用同一配置类型和驱动模块，分别离线加载原件与副本。核对目标连接的两个值、其他连接不变、点位绑定和数组索引。加载成功只表示配置通过检查，不能证明设备接受合并后的报文。
4. 在回调外等待原配置 `StopAsync()` 完成，再用副本启动原订阅。检查每轮 `Samples`、刷新间隔、写入排队和断线恢复。共享段失败影响该段全部成员，关注同值恢复时的质量通知。
5. 需要临时退回独立轮询时，停止后仅将目标开关改为 `false`，保留现有限长。要恢复升级前行为，按备份恢复**原来的两项**。例如原为 `true / 0` 就恢复 `true / 0`。仅降级 DLL 无法撤销 XML 中已明确开启的分组。

以下示例在已离线加载、尚未启动的配置 `line` 上选择单个连接。设置只影响该内存实例。

```csharp
var c = line.Connection.Single(x => x.Id == "line1");
c.AutoGroupPolling = true;
c.MaxPollingGroupLength = 32;
```

## 四驱动的长度含义

| 驱动 | 32 的含义 | 核对重点 |
| --- | --- | --- |
| Modbus TCP | 32 个保持寄存器或 32 个线圈 | 32 个寄存器可容纳 16 个 Int32，核对从站可读范围 |
| Modbus RTU | 单位同 TCP | 核对站号、波特率和串口占用 |
| S7Net | 32 字节 | 可容纳 16 个 INT，位访问扣除起始位偏移 |
| MC | 32 个 D 字或 32 个 M 位 | 仅现有 TCP 二进制、支持的地址和类型参与自动合并 |

非零限长与驱动上限取较小值，只约束自动合并。单个 40 字数组不会因此被拆成两次读取。开启分组也会让同一连接的内置读写按入队顺序执行。详见[限长与并发对照](PLC-04-RC.md)和[受限设备模拟](PLC-04-FIELD.md)。

## 离线验证

[兼容测试](../MasterServer.Lib.Plc.Tests/Acquisition/PollingXmlCompatibilityTests.cs)对四种示例各组合 3 种开关输入（缺失、false、true）和 5 种长度输入（缺失、0、17、32、65535）。检查两种校验模式、手工反序列化与绑定、保存再加载，另测双连接迁移、关闭、恢复和非法输入。可在仓库根目录运行以下离线场景。

```bash
dotnet test MasterServer.Lib.Plc.Tests -c Release --filter FullyQualifiedName~PollingXmlCompatibilityTests
```

2.4.1 正式包在每种驱动的 15 组输入中，保存再加载均保持有效值。另用仅含这两个属性、初值和省略值均改为 `true / 32` 的独立模型作反例。每种驱动直接读原输入有 7 组值发生变化，先经正式包保存再读有 12 组变化。计数包含关闭时保留的长度差异，不能当成现场故障率。

新模板测试先加载文件并保存、重载，再移除这两个新增元素还原旧模板，核对旧 XML 与无参构造都得到 `false / 0`。

另用 2.4.1 正式包编译同一客户端，分别加载正式版和本地候选版的五个 PLC 程序集。每个驱动各取新模板、旧模板、`false / 32`、`true / 0` 和 `true / 17`，共 20 份配置。两版分别保存，交给另一版加载并保存，再由原版回读。两个方向均保留分组设置、点位绑定和数组索引。

[分段测试](../MasterServer.Lib.Plc.Tests/Acquisition/SubscriptionScaleTests.cs)以 500 个连续 Int16 单点核对每轮读取次数，限长 32 时 S7 为 32 段，MC 和 Modbus RTU 为 16 段。[Modbus TCP 模拟](../MasterServer.Lib.Plc.Tests/Acquisition/ModbusFieldTests.cs)另验证限读 32 个寄存器时，两个相邻的 20 元素数组保持分开读取。现场设备、物理串口和弱网时限仍需单独验收。
