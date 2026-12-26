# PLC-04 · 2.4.0 自动分组轮询

**候选，未发布。** 既有应用不改配置时保持各自轮询。读数来自同一连接、类型一致、地址连续、间隔相同且设备允许整段访问时，可以让驱动自动合并请求。无需把单点重写成数组。

## 怎样启用

使用同版 2.4.0 核心与驱动。点位绑定后，在首次 `StartPolling` 前为选定的连接开启 `AutoGroupPolling`。下面的 `line` 沿用 [Modbus TCP 示例](../MasterServer.Lib.Plc.Modbus/README.md)的单连接配置。示例的 `Speed` 从 0 开始，若要与 `Counts` 合并，请在**测试配置**中把同为 Int16 的数组起始地址改成 1。保留地址 10 时中间有空隙，驱动仍发送两次读取。

```csharp
line.Connection[0].AutoGroupPolling = true;
line.Connection[0].MaxPollingGroupLength = 32; // 示例设备允许每次读取 32 个寄存器
var period = TimeSpan.FromMilliseconds(100);
using var speedChanges = line.Speed.DataChanged.Subscribe(value => Console.WriteLine(value));
using var countSamples = line.Counts.Samples.Subscribe(sample =>
{
    if (!sample.IsGood) Console.WriteLine(sample.Error.Message);
});
try
{
    line.Speed.StartPolling(period);
    line.Counts.StartPolling(period);
    await Task.Delay(TimeSpan.FromSeconds(5));
}
finally
{
    await line.StopAsync();
}
```

也可以在对应的 `<Connection>` 下写 `<AutoGroupPolling>true</AutoGroupPolling>`。默认值为 `false`，序列化时省略。多设备时分别设置连接，不要按列表顺序猜测设备。停止并等待在途操作结束后再改点表、间隔、连接或开关。要恢复旧行为，关闭开关再启动。程序中自行创建且不属于配置属性的节点请逐个等待 `StopPollingAsync()`。

## 读取与通知边界

多点订阅推荐在确认设备可读范围与单次上限后按连接开启。对应 XML 可加 `<MaxPollingGroupLength>32</MaxPollingGroupLength>`。零或省略时沿用下表上限，设置更大的值仍受驱动上限约束。Modbus 按寄存器数或线圈数，S7 按字节数，MC 按字数或位数。单个节点本身过长时保留原独立读取路径，须自行确保数组可读。参见[限长与写入等待对照](PLC-04-RC.md)和[前期 500 点混合点表测试](PLC-04-FIELD.md)。

- [分组逻辑](../MasterServer.Lib.Plc/PollingGroup.cs)按连接实例和传入的 `TimeSpan` 组织轮询。首次短暂等待 10 ms 以收集接连启动的节点。成员变化后下一轮重新排序。中途加入的成员可能等到下轮。每轮在所有段的读取与同步通知完成后再等一次间隔。不同周期分别运行，同一连接上的 SDK 操作仍串行。
- 各驱动只合并完全相邻、同类型、同区域的完整节点。不填补地址空隙，不合并重叠部分，不拆分单个节点参加多个组。超过下表分组上限的原数组按旧方式读取，SDK 或驱动仍可在其内部拆帧。自定义点位和数组派生类、字符串及不支持的地址保留原路径。手动读写不参加合并。
- 一段失败时该段所有成员的本轮 `Samples` 报告失败，保留最近成功的缓存。其他段继续尝试。影响会话的通信错误仍可能触发断开及重连等待。请先核对设备实际长度限制和可读区域。没有自动重放写入或在报错后逐点重试。
- 启用后，每段读取和手动读写按进入同一连接会话队列的顺序执行。已开始的操作执行完才让出会话，写后读回需再次排队。锁外按节点发布，仍按质量变化、每轮样本、数值变化的顺序处理，较新的手动读数或赋值优先保留。只启动数组时，子项仍只有变化通知。各段读取时间不同，不提供同一时刻的全表快照。
- 停止会丢弃尚未发布的结果，异步停止会等待本节点正在进行的读取或回调。回调中停止自身请调用 `StopPolling()`，在回调外等待。慢回调会影响同一轮其他点位，应把耗时处理移出回调。界面可合并刷新，报警和记录需另外确定是否允许省略中间值。

| 驱动 | 自动合并条件 | 单段上限与验证 |
| --- | --- | --- |
| [Modbus TCP](../MasterServer.Lib.Plc.Modbus/ModbusTransfer.cs) | 同站号、字节序。布尔线圈和定长保持寄存器分别处理 | 2,000 个线圈或 100 个寄存器。例如 Single 每段最多 50 个。用 NModbus TCP 回环计时 |
| [Modbus RTU](../MasterServer.Lib.Plc.ModbusRtu/README.md) | 复用 Modbus，按同一连接实例和站号分组 | 同上。500 个 Int16 每轮 5 次读、1,065 字节。用内存流收发 RTU 帧，未测物理串口 |
| [S7Net](../MasterServer.Lib.Plc.S7Net/S7TypeHelper.cs) | 同 DB 和数据区。支持 DB、输入、输出和存储区的定长数值及布尔位 | 以 222 字节为上限，SDK 依协商 PDU 分片。回环协商 240 时，500 个 INT 每轮 5 次读，另测非零位偏移跨字节 |
| [MC](../MasterServer.Lib.Plc.Mc/McBatch.cs) | TCP 二进制帧下的十进制 D 字、M 位。其他软元件、ASCII、UDP 保持原路径 | 最多 500 字或 500 位。二进制 3E 回环验证 500 个 D 区 Int16 一次读，另测 M 位顺序 |

## 500 点 Modbus TCP 前后对照

2026-12-26 在 Windows x64、i7-12700H、.NET SDK 8.0.428 下运行 Release 测试。使用同一个候选版本，分别关闭和开启分组。每种方案都用一个 TCP 回环连接和一个站号，500 个连续保持寄存器，各为 Int16。NModbus 3.0.83 从站每次请求额外等待的实测中位数约 15.3 ms。轮询间隔参数 40 ms。表中为最终一次完整运行，**不是现场性能承诺**。

| 业务调用方式 | 每轮请求数（关 → 开） | 刷新间隔 P95（关 → 开） | 250 ms 内刷新占比（关 → 开） | 全部完成 12 轮（关 → 开） |
| --- | ---: | ---: | ---: | ---: |
| 50 个数组，每组 10 点 | 50 → 5 | 2,302 → 126 ms | 60.7% → 100% | 9.52 → 1.46 秒 |
| 100 个数组，每组 5 点 | 100 → 5 | 4,722 → 126 ms | 55.9% → 100% | 18.85 → 1.46 秒 |
| 500 个独立单点 | 500 → 5 | 23,368 → 126 ms | 58.4% → 100% | 93.74 → 1.47 秒 |

每点每轮都改变数值，各方案均核对 6,000 次变化及最终缓存。单点用该点相邻两次 `DataChanged` 的间隔，数组用子项通知完成后该数组相邻两次 `DataChanged` 的间隔。各节点采满 12 轮后自行停止，合并各节点 11 个间隔求分位数。独立轮询时个别节点反复抢到会话，其他节点可能等待很久。较快节点完成后竞争减轻，因此少量间隔很短和较长的 P95 会同时出现。250 ms 是比较线。

同步主站与回环从站共用进程。为使旧路径完成计时，关闭分组时测试暂时将线程池最小工作线程数提高到至少轮询数加 4，结束后恢复。开启分组时没有提高下限。运行库不改宿主线程池。实际界面负载、弱网、长时间连续运行、真实设备与并发写入延迟未计入此对照。分散点表的收益取决于能合并的连续段比例。

[订阅测试](../MasterServer.Lib.Plc.Tests/Acquisition/SubscriptionScaleTests.cs)的常规模式每组 3 轮，另覆盖 RTU、S7 和 MC 的 500 个独立点位各 1,500 次变化。其余驱动未采用 Modbus TCP 的时间数据。[分组回归](../MasterServer.Lib.Plc.Tests/Acquisition/ModbusGroupTests.cs)覆盖混合单点与数组、字节序、周期、短响应、质量恢复、在途停止、回调重入及阻塞期间的写入。长计时仅在显式设置环境变量后启用，含 500 个独立轮询的旧路径，运行时需要足够的工作线程。

```bash
dotnet test MasterServer.Lib.Plc.Tests -c Release --filter "TestCategory=PlcGroup|TestCategory=PlcScale"
dotnet test MasterServer.Lib.Plc.Tests -c Release --no-build --filter "FullyQualifiedName~ModbusTcpKeeps" --logger "console;verbosity=detailed" --environment PLC_SCALE_ROUNDS=12
```

之前的[手动分组评估](PLC-04-SUBSCRIPTIONS.md)与 [S7 方案对照](PLC-04-BASELINE.md)记录了选型依据。
