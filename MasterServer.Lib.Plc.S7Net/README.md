# MasterServer.Lib.Plc.S7Net

**西门子 S7 客户端 · 2.5.1 · .NET Standard 2.0**

**2.5.1 修复**　数组写入前复制输入，发送数据、写后缓存及成功记录使用同一份副本。使用 2.5.1 核心库搭配 2.4.1 驱动时，旧驱动写后更新的数组缓存标为 `Local`，不会刷新读取时间。需要写入记录时请同步升级驱动。

分组轮询按点位恢复启动时的执行上下文。同一段的 `Samples` 共享主机读取结束时间 `ReadCompletedAt`，`Timestamp` 仍表示逐点创建样本的时间。

**2.5.0 点位状态与读回**　配套使用同版本核心库和驱动，可用 `point.GetState()` 或 `array.GetStates()` 查看最近成功读数、轮询质量及写入记录。`GetFreshness(TimeSpan.FromSeconds(3))` 按最近成功读取时间判断是否已满 3 秒。S7 单点和数组写成功会更新对应缓存。写后 `WriteReadback` 为 `Pending`，同一连接和原节点首次有效读回后才比较结果，无额外通信。读回相等无法证明设备已执行动作。

## 多点订阅与模板默认值

下方新建连接的 C# 和 XML 示例都显式开启自动分组并限长 32。直接构造连接或加载旧 XML 时，缺少开关仍为 `false`，缺少长度仍为 `0`。加载已有文件时保留原设置。

如需迁移已有单连接配置 `line`，先核对设备可读范围，在首次 `StartPolling` 前设置以下两项。临时回退时先停止轮询，再把开关设为 `false`。

```csharp
var connection = line.Connection[0];
connection.AutoGroupPolling = true;
connection.MaxPollingGroupLength = 32;
```

32 表示每段最多 32 字节，最多可合并 16 个连续 INT。请按设备上限调整。使用 XML 时，在目标 `<Connection>` 内配置以下两项。

```xml
<AutoGroupPolling>true</AutoGroupPolling>
<MaxPollingGroupLength>32</MaxPollingGroupLength>
```

在同一连接、区域、DB、类型和周期内合并连续的单点与数组。支持数据块、输入、输出和存储区的定长数值及布尔位。每段最多 222 字节，实际分片由 S7netplus 按协商的 PDU 决定。字符串、计数器、定时器和超出上限的单个数组仍走原路径。

在连接内设置 `<MaxPollingGroupLength>101</MaxPollingGroupLength>`，每段最多 101 字节，可容纳 50 个完整 INT。合并布尔位时会计入起始位偏移。零或省略时沿用驱动上限，不能通过该设置提高驱动上限。单个数组本身过长时请手动拆分。

启用自动分组时，同一连接上的分段读取与手动读写按入队顺序执行。已开始的通信不会被打断。

共享读取失败时，该段成员本轮均报告失败并保留上次成功值。修改连接、点表或开关前，请先等待轮询停止，再重新启动。

## 配置与读写

本包附带中文 XML 智能提示。例如 DB、Addr 与 BitAdr 的提示分别说明数据块编号、字节偏移和布尔位偏移。

使用 `PlcConfig.LoadFile<Line>("line.xml", "S7Net")` 可以一步加载、校验并绑定点位。默认离线检查CPU、机架、槽号、DB 与数字字节偏移、位号及字符串长度。请拆分 DB 和 Addr，例如 DB="1" Addr="2"。配置错误见 `PlcConfigException.Errors` 的 Path 和 Message。代码构造的对象可先调用 `line.Validate()`。手动注册、显式连接、原读写入口继续可用。数组用 `line.Counts.ReadResult()`，只有成功时才使用 Value。

按存储区、数据块号和字节偏移读写西门子 PLC。下面以 S7-1200 的 DB1 为例。

## 1. 安装

在装有 .NET 8 SDK 的终端中新建控制台项目。保留模板的隐式 using 和顶级语句。

```bash
dotnet new console -n S7NetDemo -f net8.0
cd S7NetDemo
dotnet add package MasterServer.Lib.Plc.S7Net --version 2.5.1
```

NuGet 会一并还原 PLC 核心库和 S7netplus 0.20.0。已有项目只需执行最后一条命令。若已直接引用 PLC 核心库，请同步升级到 2.5.1。

## 2. 先在本机验证配置

把下面的代码完整替换到 `Program.cs`。没有 `line.xml` 时使用代码中的参数。默认运行只绑定点位，不连接设备，也不写入。示例读取 DB1 的一个 INT 和两个连续 INT。

```csharp
using MasterServer.Lib.Plc;
using MasterServer.Lib.Plc.S7Net;

bool fromXml = File.Exists("line.xml");
var line = fromXml ? PlcConfig.LoadFile<Line>("line.xml", "S7Net") : new Line
{
    Connection = new()
    {
        new S7ConnectInfo
        {
            Id = "line1", TimeOut = 5000, ReConnectSeconds = 2,
            AutoGroupPolling = true, MaxPollingGroupLength = 32,
            Address = "127.0.0.1", Port = 102, CpuType = S7.Net.CpuType.S71200,
            Rack = 0, Slot = 1
        }
    },
    Speed = new S7Item<short> { Name = "Speed", Addr = "2" },
    Counts = new S7Array<short>
    {
        Addr = "10",
        DataItems = new() { new() { Name = "A" }, new() { Name = "B" } }
    }
};

if (!fromXml) line.InitializeArrayNodes();
using var speed = line.Speed ?? throw new InvalidDataException("缺少 Speed");
using var counts = line.Counts ?? throw new InvalidDataException("缺少 Counts");
Console.WriteLine($"配置就绪，速度地址 {speed.Addr}，计数项 {counts.Length} 个");

try
{
    if (args is ["--read"])
    {
        var result = speed.ReadResult();
        if (!result.IsSuccess)
            throw new IOException($"速度读取失败（{result.Failure}）", result.Error);
        Console.WriteLine($"速度 = {result.Value}");
        var values = await counts.ReadAsync();
        Console.WriteLine($"计数 = {string.Join(", ", values)}");
    }
    else if (args is ["--watch"])
    {
        using var sub = speed.Samples.Subscribe(sample =>
        {
            if (sample.IsGood)
                Console.WriteLine($"{sample.Timestamp:O} 速度 = {sample.Value}");
            else
                Console.Error.WriteLine(sample.Error.Message);
        });
        speed.StartPolling(TimeSpan.FromMilliseconds(500));
        await Task.Delay(TimeSpan.FromSeconds(10));
    }
}
finally
{
    await line.StopAsync();
}

public sealed class Line : BasePlcConfig
{
    public DataItem<short> Speed { get; set; } = null!;
    public ArrayNode<short> Counts { get; set; } = null!;
}
```

在项目目录执行 `dotnet run`，应看到 `配置就绪，速度地址 2，计数项 2 个`。这一步只确认对象能绑定，无法判断地址是否存在或设备是否在线。

## 3. 改用 XML 配置

可选。在运行命令的工作目录新建 `line.xml`，复制以下内容后再次执行 `dotnet run`。程序优先使用该文件。发布程序时请随应用部署它，或自行改用固定路径。

```xml
<Line xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
  <Connection xsi:type="S7ConnectInfo">
    <Id>line1</Id>
    <Address>127.0.0.1</Address>
    <Port>102</Port>
    <CpuType>S71200</CpuType>
    <Rack>0</Rack>
    <Slot>1</Slot>
    <TimeOut>5000</TimeOut>
    <ReConnectSeconds>2</ReConnectSeconds>
    <AutoGroupPolling>true</AutoGroupPolling>
    <MaxPollingGroupLength>32</MaxPollingGroupLength>
  </Connection>
  <Speed xsi:type="S7ItemOfInt16" Name="Speed" Addr = "2" />
  <Counts xsi:type="S7ArrayOfInt16" Addr = "10">
    <DataItem Name="A" />
    <DataItem Name="B" />
  </Counts>
</Line>
```

`Speed` 和 `Counts` 对应 `Line` 的属性名。数组按 `DataItem` 的数量和顺序确定长度与索引。只有一个连接时可以省略 `ConnectionId`。配置多台设备时，每个 `Connection` 要有唯一的 `Id`，并在每个顶层点位和数组上写明 `ConnectionId="line1"`。Id 区分大小写，子项跟随数组。

## 4. 对照设备设置并读取

按设备实际参数填写 IP、端口、`CpuType`、机架 `Rack` 和插槽 `Slot`。请先在工程中核对允许绝对地址访问的数据块与偏移表。

| 目标 | 点位设置 | 占用范围 |
| --- | --- | --- |
| DB1.DBW2 | `S7Item<short>`，`Addr = "2"` | 字节 2、3 |
| DB1.DBW10 和 DB1.DBW12 | `S7Array<short>`，`Addr = "10"`，两个子项 | 字节 10 至 13 |
| DB3.DBX4.2 | `new S7Item<bool> { DB = 3, Addr = "4", BitAdr = 2 }` | 字节 4 的第 2 位，位号从 0 开始 |
| DB3.DBD6 | `new S7Item<float> { DB = 3, Addr = "6" }` | 字节 6 至 9 |

- 默认 `DataType = DataType.DataBlock`、`DB = 1`。`Addr` 只填十进制字节偏移。改用 DB3 时，XML 在对应点位或数组上增加 `DB="3"`。
- 单点与数组可用 `bool`、`byte`、`short`、`ushort`、`int`、`uint`、`float`、`double`。先按 PLC 类型和宽度选型，例如 INT 用 `short`，DINT 用 `int`，REAL 用 `float`。单点 `BitAdr` 取 0 到 7，布尔数组从起始字节的第 0 位开始。
- S7 STRING 用 `S7Item<string>`，`Length` 指定 1 到 254 的最大内容字节数。数据块还需预留两个头字节，例如 `Length="20"` 占 22 字节。

确认使用已授权的测试设备和可读地址，修改当前生效的代码或 XML。以下两条命令分别执行一次读取和约 10 秒的速度轮询。

```bash
dotnet run -- --read
dotnet run -- --watch
```

- `TryRead` 返回 false 时忽略输出值。`ReadAsync()` 在读取失败时抛出异常。`Samples` 提供每轮结果，失败不会把最后一个有效值改成零。
- 只关心数值变化时订阅 `speed.DataChanged`。轮询时数组变化事件的 `NewArray` 是完整快照，`ChangedIndexes` 是变动下标。`counts["A"].Data` 是已读缓存。
- `TimeOut` 以毫秒为单位，`ReConnectSeconds` 以秒为单位。连接失败后由之后的访问触发重连。复用连接对象，轮询中的同步读操作可能需要等到超时才能结束。单独停止点位用 `await speed.StopPollingAsync()`，关闭整套配置用 `await line.StopAsync()`。

### 连续点位怎样减少请求

上例的两个 INT 位于 DB1 的字节 10 至 13。需要一起刷新时，订阅 `counts.Samples` 并调用一次 `counts.StartPolling(TimeSpan.FromMilliseconds(200))`。每轮先检查 `sample.IsGood`，再按顺序从 `sample.Value[0]`、`sample.Value[1]` 取值。失败时子项缓存仍可能保留上一次读数。200 毫秒是每轮结束后的等待时间。

若只关心 A 的数值变化，可以订阅 `counts["A"].DataChanged`，无需再启动子项轮询。每轮质量仍看 `counts.Samples`。

同一数据区和 DB 内只合并已确认连续可读的同类型值。子项地址不会让数组跳过中间字节。遇到间隔、访问限制或不同刷新周期，分开配置。较长数组可能由 S7netplus 按协商的报文容量拆分。默认情况下单点轮询各自读取。

## 5. 写入与排错

**写入会改变设备数据。** 仅在隔离台架上确认点位可写、值域和设备状态后，才将下面的调用放入示例的 `try` 内。示例程序本身没有写入分支。

- 单点写入用 `speed.Write((short)120)`，数组写入用 `counts.Write(new short[] { 10, 20 })`。可写入数组前缀。布尔数组逐位写入，跨字节后从下一字节的第 0 位继续。
- 检查布尔返回值并处理通信异常。超时或失败时可能已有部分数据生效，先读回核对，再决定是否重试。
- 能连接但读不到数据时，检查 CPU 与槽位、DB 访问权限、绝对偏移和长度。读取字符串时核对 PLC 中声明的最大长度。
- XML 提示类型未知时，核对模块名 `S7Net`、`xsi:type` 的大小写以及实际安装的包。泛型 `short` 对应 `Int16`，`float` 对应 `Single`，`bool` 对应 `Boolean`。

---

维护者 [dengjianhua](https://github.com/22Eric) · [NuGet](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net) · [私下报告安全问题](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net/ContactOwners)
