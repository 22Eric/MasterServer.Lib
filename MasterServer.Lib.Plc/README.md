# MasterServer.Lib.Plc

**PLC 点位、连接与轮询 · 2.5.1 · .NET Standard 2.0**

**2.5.1 修复**　数组在写入前复制请求，编码、分块和成功记录共用该副本。复制期间请勿修改输入。轮询回调里单读子项可以更新缓存，父数组的首次有效读回仍独立比较。旧驱动直接调用 `UpdateDataItems` 只更新 `Local` 缓存，成功读取应调用 `CacheRead`。Modbus 读回同时核对站号和字节序。

本包提供各协议共用的配置、单点、数组、采样和连接生命周期。下方示例在内存中模拟一次通信故障，无需设备。连接真实设备时直接安装对应驱动，NuGet 会自动带入本包。

分组轮询按点位恢复启动时的执行上下文。同一段的 `Samples` 共享主机读取结束时间 `ReadCompletedAt`，`Timestamp` 仍表示逐点创建样本的时间。

## 多点订阅与模板默认值

四驱动的新建多点模板显式设置 `AutoGroupPolling = true` 和 `MaxPollingGroupLength = 32`。直接构造连接时仍为 `false / 0`。旧 XML 缺开关时保持关闭，缺长度或显式为零时沿用驱动上限。加载旧文件无需补值。

如需迁移已绑定的单连接配置 `line`，先确认设备允许连续读取，再在首次 `StartPolling` 前设置。临时回退时先停止轮询，再将开关设为 `false`。

```csharp
var connection = line.Connection[0];
connection.AutoGroupPolling = true;
connection.MaxPollingGroupLength = 32;
```

使用 XML 时，在目标 `<Connection>` 内配置以下两项，按设备上限和协议单位调整。

```xml
<AutoGroupPolling>true</AutoGroupPolling>
<MaxPollingGroupLength>32</MaxPollingGroupLength>
```

内置驱动可合并同一连接实例、相同间隔、相同区域和类型的连续单点与数组。按原来的节点订阅质量、样本和数值变化。只轮询父数组时，仍由父数组提供每轮样本。派生类和不适合合并的地址走原路径。一轮共享读取和同步通知完成后再等待指定间隔。中途加入的点位从下一轮开始，慢回调会延迟同一轮的其他点位。

单位随驱动而定，Modbus 使用寄存器或线圈，S7 使用字节，MC 使用字或位。零或省略时沿用驱动上限，超过驱动上限仍按驱动上限。此项只约束自动合并，超长的单个数组仍按原方式独立读取，请按设备限制手动分段。

开启自动分组后，内置驱动在同一连接上按入队顺序执行每段读取和手动读写，已排队的写入无需等整轮轮询结束。进行中的通信不会被打断。写入和读回分别排队，超时后请核对设备状态。

共享读取失败时，该段成员本轮均报告失败并保留上次成功值。修改连接、点表或开关前，请先等待轮询停止，再重新启动。

按业务需要设置快、中、慢几个周期。相同点数下，地址越分散，每轮需要的通信次数通常越多。用同一点连续两次成功的 `Samples` 观察实际刷新间隔，单独记录失败和恢复时间。数值不变时仍有样本，不能仅凭 `DataChanged` 的次数判断刷新速度。

## 配置与读写

支持 XML 加载、离线校验和统一读取结果。请将核心库和使用的驱动统一升级至 2.5.1。

### 在编辑器里选择 API

本包附带与程序集同名的中文 XML 文档。输入 `line.Speed.` 查看补全列表，或悬停在方法上查看参数、结果和可用的替代方法。

- **【推荐】** 同步读取并定位错误用 `ReadResult()`，只看成功与否用 `TryRead(out ...)`，每轮采样用 `Samples`。
- **普通入口** 不加标签。例如 `ReadAsync()` 可直接等待，失败时处理异常。
- **【高级】** 手动注册协议类型用 `Installer.Install`。首次接入 XML 推荐 `PlcConfig.LoadFile`。
- **【兼容】** 单点和数组的 `Read()`、`Read(connection)` 继续保留。新代码分别优先使用 `ReadResult()`、`ReadResult(connection)`，先判断 `IsSuccess` 再取值。2.4.1 已提供这些入口。旧方法是否废弃留待后续评审，目前没有新增编译警告或移除计划。

### 从 XML 到首次读取

沿用 S7Net 驱动说明中的 `Line` 类和 `line.xml`，引用 `MasterServer.Lib.Plc` 命名空间。将文件路径和模块名传给加载器即可完成注册、反序列化、校验和绑定，无需 IoC。**加载不连接设备，调用 ReadResult 会发起一次实际读取**，请先确认测试设备和只读地址。

```csharp
try
{
    var line = PlcConfig.LoadFile<Line>("line.xml", "S7Net");
    try
    {
        var result = line.Speed.ReadResult();
        if (result.IsSuccess)
            Console.WriteLine($"速度 {result.Value}");
        else
            Console.Error.WriteLine($"{result.Failure} {result.Error?.Message}");
    }
    finally { await line.StopAsync(); }
}
catch (PlcConfigException ex)
{
    foreach (var error in ex.Errors)
        Console.Error.WriteLine($"{error.Path} {error.Message}");
}
```

- 流输入用 `PlcConfig.Load<Line>(stream, "S7Net", "Mc")`，由调用方释放流。模块名取自应用选择的已安装驱动。仍可先手动 `Installer.Install` 再省略模块名。类型注册在进程内共享，避免运行时并发改写 `Installer.ExtraXmlTypes`。
- XML 禁止 DTD。文件错误、模块加载失败、无法反序列化（含未知 `xsi:type`）会直接抛出相应异常。只有解析完成后的配置检查才汇总为 `PlcConfigException.Errors`。
- 代码构造的配置可先调用 `line.Validate()`，返回空列表表示检查通过。该操作不会绑定、修改缓存或访问设备。通过后调用原来的 `line.InitializeArrayNodes()`。检查包括连接选择与协议、驱动参数、点位地址、数组结构及同一数组内重复的非空名称，路径如 `Counts.DataItems[1].Name`。名称按大小写区分，允许无地址的展示子项和省略可选点位。现场范围与权限仍需核实。
- 若运行时才提供连接，用 `PlcConfig.Load<Line>(stream, false, "S7Net")` 或对应的 `LoadFile` 重载，仅执行原有绑定检查。手动注册及原来的同名索引取首项行为保留。独立数组先调用 `InitializeDataItems()`，再用 `array.ReadResult(connection)`。独立连接由调用方断开。

### 读写结果对照

单点和数组均支持 `ReadResult()` 和 `ReadResult(connection)`。仅在 `IsSuccess` 时使用 `Value`，包括 0、false 和含零的数组。成功时 `Failure` 为 `None`，失败时通过 `Error` 查看异常。读取只检查本次连接与点位，完整点表请用 `Validate()`。

| Failure | 处理方式 |
| --- | --- |
| Binding | 检查父配置、ConnectionId 或显式连接类型 |
| Configuration | 检查参数、地址或数组索引，查看 PlcConfigException.Errors |
| Timeout | 驱动抛出 TimeoutException 或套接字 TimedOut，包含内部异常链 |
| Communication | 其他驱动、连接或响应解码失败。SDK 只报告取消或一般 I/O 错误时，查看原异常 |

下表针对内置驱动在已选定连接后的行为。断线与超时在旧入口的表现相同。

| 驱动 | 单点 Read 失败 | 数组 Read 失败 | 通信失败时 Write（单点 / 数组） | 写成功后更新缓存（单点 / 数组） |
| --- | --- | --- | --- | --- |
| S7Net | default | 抛异常 | false / false | 是 / 是 |
| Mc | default | 空数组 | false / false | 是 / 否 |
| Modbus TCP | default | 抛异常 | false / 可抛异常 | 否 / 否 |
| Modbus RTU | default | 抛异常 | false / 可抛异常 | 否 / 否 |

四种驱动读取有效零值时 `TryRead` 返回 true，通信失败返回 false，`ReadAsync` 失败时等待任务会抛异常。无参的旧入口在解析连接失败时可直接抛异常，包括 `TryRead(out ...)`。读取失败保留最近的有效缓存。写成功不能替代设备读回确认。自定义驱动应在 `ReadChecked` 失败时抛出异常，已被驱动吞掉的错误无法从默认值推断。

## 点位状态与读回

**2.5.0 新增。** 请配套使用同版本核心库及驱动。

只取缓存值可继续使用 `Data`。判断最近成功读数是否过期或查看轮询质量时，单点推荐 `GetState()`，数组推荐 `GetStates()`。假设 `point` 是已绑定的点位，以下查询不发起通信。

```csharp
var state = point.GetState();
var freshness = state.GetFreshness(TimeSpan.FromSeconds(3));
if (freshness == PlcFreshness.Fresh)
    Console.WriteLine($"最近读数 {state.LastReadValue}，完成于 {state.LastReadAt:O}");
if (state.LastPollSucceeded == false)
    Console.WriteLine($"最近轮询失败于 {state.LastPollAt:O}");
if (state.WriteReadback == PlcWriteReadback.Mismatched)
    Console.WriteLine($"请求写入 {state.LastWriteValue}，首次读回 {state.ReadbackValue}");
```

- `Data` 和 `Source` 描述缓存及来源。手动赋值为 `Local`。各驱动写后是否更新缓存仍按上表执行。最近成功读数单独保留，合法零值也有读取时间。
- 有效期由业务指定，必须大于零。首次成功前为 `Unread`，从最近成功读取结束起算，达到有效期或判断时刻早于读取时为 `Expired`。可传入第二个参数指定判断时刻。停止轮询后仍可查询，不会自动发送过期事件。
- 手动成功读取和成功轮询都刷新 `LastReadAt`。只有已提交的轮询更新 `LastPollSucceeded`，首次提交前为空。失败不刷新读数。同值恢复时质量和读取时间更新，值变化通知仍去重。在 `Samples` 回调内使用本轮样本，状态在回调之后提交。
- 驱动报告写入成功后记录请求值与时间，`WriteReadback` 为 `Pending`。同一连接实例、设备地址和节点随后首次提交的有效读回按类型默认相等规则比较，结果为 `Matched` 或 `Mismatched`，保留到下次成功写入。不会主动读回或重试。读回相等只表明当时值相同，无法证明设备已执行动作。写入失败或超时可能部分生效，状态仍描述上一次成功写入，务必单独核实本次结果。
- `array.GetStates()` 按子项顺序分别取快照。写入前缀只记录对应位置，须通过原数组读回。独立读取子项不能确认父数组写入。可以用 `array.DataItems[i].GetState()` 查询单个位置。更换设备或点表时建议创建新节点，状态历史随节点保留。
- 自定义驱动可沿用 `CacheRead` 提交成功读取。写入记录由内置驱动提供，直接调用 SDK 或给 `Data` 赋值不产生写入记录。

## 2.2.1 修复

- 轮询开始后，手动读取成功或给 `Data` 赋值时，本轮旧结果不会再覆盖这个点位。数组按子项分别判断。通知仍按质量、`Samples`、值变化的顺序触发。回调参数表示本轮读数，此时 `Data` 可能已经更新。
- 已配置的数组至少需要一个非空子项。缺少子项、空列表或列表中有 null 时，`InitializeArrayNodes()` 抛出带属性路径的 `InvalidOperationException`，例如 `Temperatures.DataItems[1]`。可选数组可整体省略，仅展示的子项仍可省略地址。

## 安装

以下示例使用 .NET 8 SDK 和控制台模板的隐式 using。已有项目可跳过前两条命令。

```bash
dotnet new console -n PlcDemo -f net8.0
cd PlcDemo
dotnet add package MasterServer.Lib.Plc --version 2.5.1
```

## 连设备时选哪个包

在项目目录中按下表选择协议包，版本统一使用 `2.5.1`。每个驱动的 NuGet README 都有可独立运行的 C# 和 XML 示例。

| 设备 | NuGet 包 | 连接类型 | XML 模块名 |
| --- | --- | --- | --- |
| Modbus TCP | MasterServer.Lib.Plc.Modbus | ModbusConnectInfo | Modbus |
| Modbus RTU 串口 | MasterServer.Lib.Plc.ModbusRtu | ModbusRtuConnectInfo | ModbusRtu |
| 三菱 MC | MasterServer.Lib.Plc.Mc | McConnectInfo | Mc |
| 西门子 S7 | MasterServer.Lib.Plc.S7Net | S7ConnectInfo | S7Net |

## 第一次运行

用下面的内容替换 `Program.cs`，执行 `dotnet run`。第一行应为 `手动读取 1`。随后会看到一次模拟超时，缓存仍为 1，下一轮恢复并输出 3。程序在收到恢复样本后自行退出。

```csharp
using MasterServer.Lib.Plc;

var line = new Line
{
    Connection = new() { new DemoConnection { Id = "local" } },
    Count = new Counter { Name = "Count", ConnectionId = "local" }
};
line.InitializeArrayNodes();
using var count = line.Count;
var recovered = new TaskCompletionSource<bool>(
    TaskCreationOptions.RunContinuationsAsynchronously);

try
{
    if (count.TryRead(out var first))
        Console.WriteLine($"手动读取 {first}");

    using var samples = count.Samples.Subscribe(sample =>
    {
        if (!sample.IsGood)
        {
            Console.WriteLine($"{sample.Error.Message}，缓存仍为 {count.Data}");
            return;
        }
        Console.WriteLine($"{sample.ReadCompletedAt:O} 采样值 {sample.Value}");
        recovered.TrySetResult(true);
    });
    count.StartPolling(TimeSpan.FromMilliseconds(200));
    await recovered.Task.WaitAsync(TimeSpan.FromSeconds(5));
}
finally
{
    await line.StopAsync();
}

public sealed class Line : BasePlcConfig
{
    public DataItem<int> Count { get; set; } = null!;
}

public sealed class DemoConnection : ConnectInfo
{
    public override bool IsConnected() => true;
}

public sealed class Counter : DataItem<int>
{
    private int value;
    public override int Read(ConnectInfo conn)
    {
        if (++value == 2) throw new TimeoutException("模拟超时");
        return CacheRead(value);
    }
}
```

## 把模拟点换成实际点位

1. 在 `Line` 中声明公开的 `DataItem<T>` 或 `ArrayNode<T>` 属性。创建对象时用具体驱动类型。例如安装 Modbus 驱动后，`Count` 可赋值为 `new ModbusItem<int> { Addr = "0" }`，连接改用配置好 IP、端口和站号的 `ModbusConnectInfo`。同时引入 `MasterServer.Lib.Plc.Modbus` 命名空间。
2. 也可以在应用启动时调用 `Installer.Install("Modbus")`。按表中模块名逐个加载需要的驱动，用 `new XmlSerializer(typeof(Line), Installer.ExtraXmlTypes.Distinct().ToArray())` 反序列化。根元素与配置类同名，点位元素与属性同名，`xsi:type` 指明具体类型，如 `ModbusItemOfInt32`。
3. 调用 `line.InitializeArrayNodes()`。它同时绑定单点和数组。单连接可省略 `ConnectionId`，多连接必须有非空、唯一的 `Id`，每个顶层点位和数组通过大小写一致的 `ConnectionId` 选择同协议的连接。
4. 数组用 `DataItems` 列表定义顺序和长度。每个子项会获得从 0 开始的 `Index`。为子项设置唯一的 `Name`，读完整个数组后可用 `array["A"].Data` 访问缓存。子项不能切换到其他连接。

## 如何判断读写成功

| 需要 | 调用方式 | 注意事项 |
| --- | --- | --- |
| 读取一次 | `point.TryRead(out var value)` | 返回 false 时忽略 value。绑定错误可能在查找连接时直接抛出 |
| 指定连接读取 | `point.TryRead(connection, out var value)` | 显式传入匹配协议的连接，可独立于配置使用 |
| 异步读取 | `await point.ReadAsync()` | 失败抛异常。内置实现将同步读取移到工作线程 |
| 写入 | `point.Write(value)` 或 `array.Write(values)` | 检查返回值和异常，先确认地址可写。超时后先读回核实，避免重复执行 |
| 查看缓存 | `point.Data` | 不触发通信。初始值和上次成功值都不能单独证明设备当前在线 |

保留的 `Read()` 和 `Read(connection)` 在部分驱动失败时可能返回默认值。业务上需要区分 0、false 与通信故障时，使用 `TryRead`、`ReadAsync` 或轮询样本。

## 选择轮询事件并关闭连接

- `Samples` 在每轮发布结果。两个时间均为主机 UTC 时间，不能当作设备时钟。用最近一次成功样本的 `ReadCompletedAt` 判断新鲜度。失败时该字段记录失败尝试的结束时间，不能刷新成功记录。即使值相同，恢复成功也会产生新样本。先看 `IsGood`，成功时直接用 `Value`，失败时看 `Error`。通知先于本轮缓存提交，回调内的 `Data` 可能还是前一轮的值。
- `PollingQualityChanged` 在首次收到结果和好坏状态切换时通知。`DataChanged` 仅在轮询发现有效值变化时通知，初值与默认值相同可能没有事件。直接读取不会触发这些轮询事件。
- 数组的 `DataChanged` 提供 `NewArray` 完整快照和 `ChangedIndexes`、`OldValues`、`ChangedValues`。按相同位置配对这三个变更列表。
- 每个点位的轮询串行执行，一轮完成后再等待指定间隔。订阅回调应尽快返回。需在回调中停止时调用 `StopPolling()`，不要同步等待当前回调结束。
- 评估刷新周期时，用单调时钟记录同一订阅连续两次 `Samples` 回调的间隔，同时检查质量。实际间隔还包括同一连接上的排队、通信和通知耗时。未开启自动分组时，各个单点分别读取。
- 对刷新要求相同、类型一致且地址连续的点位，可按驱动规则配置数组，只启动数组轮询并订阅数组的 `Samples`。若采用配置中的 `PollInterval`，显式调用 `array.StartPolling(TimeSpan.FromMilliseconds(array.PollInterval))`。数据量较大时一次数组读取可能涉及多个请求。
- 只启动父数组轮询时，可对每个子项单独订阅 `DataChanged`。每轮结果和通信质量由父数组的 `Samples` 和 `PollingQualityChanged` 报告，子项不会转发这两个通知。界面若要同时显示几百个值，优先订阅数组的 `DataChanged`，按 `ChangedIndexes` 一次更新多个控件。同步回调耗时会推迟下一轮读取。
- 在回调外用 `await point.StopPollingAsync()` 等待在途采集结束。关闭配置时用 `await line.StopAsync()` 等待各节点停止并断开连接。释放订阅与节点，独立使用的连接由调用方执行 `connection.Disconnect()`。
- `TimeOut` 单位为毫秒，默认 5000。`ReConnectSeconds` 单位为秒，默认 1。复用连接实例，失败后由后续操作触发重连。若需要记录故障，可让应用通过 `MasterServer.Lib.Logging.LogProvider` 接入自己的日志工厂。

## 从旧版升级到 2.5.1

- 同步升级核心库和已使用的驱动。已有单连接 XML 可以继续省略 `ConnectionId`。多个连接时要逐个指定，例如下面的 XML 片段把 `Count` 绑定到第二台设备。显式传入连接的读写重载仍使用调用方指定的实例。

```xml
<Line xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
  <Connection xsi:type="ModbusConnectInfo">
    <Id>line-a</Id><Address>192.0.2.10</Address><Port>502</Port><SlaveId>1</SlaveId>
  </Connection>
  <Connection xsi:type="ModbusConnectInfo">
    <Id>line-b</Id><Address>192.0.2.11</Address><Port>502</Port><SlaveId>1</SlaveId>
  </Connection>
  <Count xsi:type="ModbusItemOfInt32" Addr="0" ConnectionId="line-b" />
</Line>
```

- 同一 `ConnectInfo` 实例的内置驱动读写会串行执行。不同实例即使 Id 相同也不共享会话。直接使用 `Connect` 返回的 SDK 客户端时要自行协调访问。替换整个配置前，先等待旧配置的 `StopAsync()` 完成。
- 停止轮询会丢弃仍在读取的结果，必须等同步设备 I/O 返回或超时才能完成关闭。自定义驱动可像上面的 `Counter` 一样返回 `CacheRead(value)`。如果旧版 `Read` 吞掉了异常，请重写 `ReadChecked`，在失败时抛出异常。
- Modbus 的大端多字值按高字在前处理。升级后用已知值核对数组和 double 的字序。Modbus、MC、S7 支持写入非空数组前缀。

---

维护者 [dengjianhua](https://github.com/22Eric) · [NuGet](https://www.nuget.org/packages/MasterServer.Lib.Plc) · [私下报告安全问题](https://www.nuget.org/packages/MasterServer.Lib.Plc/ContactOwners)
