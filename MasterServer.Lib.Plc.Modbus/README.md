# MasterServer.Lib.Plc.Modbus

**Modbus TCP 客户端 · 2.5.1 · .NET Standard 2.0**

**2.5.1 修复**　读回核对连接实例、地址、端口、站号和字节序。自定义 `BaseModbusConnectInfo` 也会检查站号和字节序。数组在编码前复制输入，寄存器和线圈的分块写入与成功记录使用同一份数据。

分组轮询按点位恢复启动时的执行上下文。同一段的 `Samples` 共享主机读取结束时间 `ReadCompletedAt`，`Timestamp` 仍表示逐点创建样本的时间。

**2.5.0 点位状态与读回**　配套使用同版本核心库和驱动，可用 `point.GetState()` 或 `array.GetStates()` 查看最近成功读数、轮询质量及写入记录。`GetFreshness(TimeSpan.FromSeconds(3))` 按最近成功读取时间判断是否已满 3 秒。Modbus TCP 写成功保留原缓存。写后 `WriteReadback` 为 `Pending`，同一连接和原节点首次有效读回后才比较结果，无额外通信。读回相等无法证明设备已执行动作。

## 多点订阅与模板默认值

下方新建连接的 C# 和 XML 示例都显式开启自动分组并限长 32。直接构造连接或加载旧 XML 时，缺少开关仍为 `false`，缺少长度仍为 `0`。加载已有文件时保留原设置。

如需迁移已有单连接配置 `line`，先核对设备可读范围，在首次 `StartPolling` 前设置以下两项。临时回退时先停止轮询，再把开关设为 `false`。

```csharp
var connection = line.Connection[0];
connection.AutoGroupPolling = true;
connection.MaxPollingGroupLength = 32;
```

32 表示每段最多 32 个保持寄存器或 32 个线圈。请按设备上限调整。使用 XML 时，在目标 `<Connection>` 内配置以下两项。

```xml
<AutoGroupPolling>true</AutoGroupPolling>
<MaxPollingGroupLength>32</MaxPollingGroupLength>
```

相同站号、类型、周期和字节序的相邻点位或数组可共享一次读取。驱动上限为 100 个保持寄存器或 2,000 个线圈。只合并完整节点，字符串和超过上限的数组按原方式读取。500 个连续 Int16 单点按模板限长 32 分为 16 段，按驱动上限分为 5 段。

例如设备限读 32 个寄存器，采用上述设置时，两个相邻的 20 元素 Int16 数组会分别读取。启用分组且长度为零或省略时，按驱动上限合成 40 个寄存器，会被该设备拒绝。同一连接两类读取使用同一配置值。单个数组本身过长时仍需手动拆分。修改前请停止轮询。

启用自动分组时，同一连接上的分段读取与手动读写按入队顺序执行。已开始的通信不会被打断。

写入和随后的读回各自排队。轮询间隔从整轮读取和同步回调结束后开始计算。评估分散点表时，请按周期分别统计实际请求数和相邻成功 `Samples` 的时间差，并检查写入等待时间。写入中途断线时，先独立读回确认设备状态，避免重复执行命令。

## 配置与读写

本包附带中文 XML 智能提示。查询每个值占用的寄存器数，推荐使用 `IDataConverter.GetLength()`。读取字符串时按 `Length` 指定寄存器数量。

| 保留的旧方法 | 推荐调用 | 寄存器数 |
| --- | --- | --- |
| `BoolConvert.GetDataLength()` | `BoolConvert.GetLength()` | 1 |
| `FloatConvert.GetDataLength()` | `FloatConvert.GetLength()` | 2 |
| `IntConvert.GetDataLength()` | `IntConvert.GetLength()` | 2 |

以上三项在 2.4.1 已可直接改用同一实例的 `GetLength()`。2.5.0 保留旧方法，不新增编译警告。后续版本将逐项评估是否废弃，尚未确定废弃或移除日期。

使用 `PlcConfig.LoadFile<Line>("line.xml", "Modbus")` 可以一步加载、校验并绑定点位。默认离线检查TCP 的 IP、端口、站号、字节序以及完整寄存器或线圈范围。起始地址 65535 不能放下一个 Int32。配置错误见 `PlcConfigException.Errors` 的 Path 和 Message。代码构造的对象可先调用 `line.Validate()`。手动注册、显式连接、原读写入口继续可用。数组用 `line.Counts.ReadResult()`，只有成功时才使用 Value。

通过 TCP 读取和写入线圈、保持寄存器。需要串口 RTU 时请安装 `MasterServer.Lib.Plc.ModbusRtu`。

## 1. 安装

在装有 .NET 8 SDK 的终端中新建控制台项目。保留模板的隐式 using 和顶级语句。

```bash
dotnet new console -n ModbusDemo -f net8.0
cd ModbusDemo
dotnet add package MasterServer.Lib.Plc.Modbus --version 2.5.1
```

NuGet 会一并还原 PLC 核心库和 NModbus 3.0.83。已有项目只需执行最后一条命令。若已直接引用 PLC 核心库，请同步升级到 2.5.1。

## 2. 先在本机验证配置

把下面的代码完整替换到 `Program.cs`。没有 `line.xml` 时使用代码中的参数。默认运行只绑定点位，不连接设备，也不写入。示例读取保持寄存器偏移 0 的速度和偏移 10、11 的两个计数值。

```csharp
using MasterServer.Lib.Plc;
using MasterServer.Lib.Plc.Modbus;

bool fromXml = File.Exists("line.xml");
var line = fromXml ? PlcConfig.LoadFile<Line>("line.xml", "Modbus") : new Line
{
    Connection = new()
    {
        new ModbusConnectInfo
        {
            Id = "line1", TimeOut = 5000, ReConnectSeconds = 2,
            AutoGroupPolling = true, MaxPollingGroupLength = 32,
            Address = "127.0.0.1", Port = 502, SlaveId = "1"
        }
    },
    Speed = new ModbusItem<short> { Name = "Speed", Addr = "0" },
    Counts = new ModbusArray<short>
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

在项目目录执行 `dotnet run`，应看到 `配置就绪，速度地址 0，计数项 2 个`。这一步只确认对象能绑定，无法判断地址是否存在或设备是否在线。

## 3. 改用 XML 配置

可选。在运行命令的工作目录新建 `line.xml`，复制以下内容后再次执行 `dotnet run`。程序优先使用该文件。发布程序时请随应用部署它，或自行改用固定路径。

```xml
<Line xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
  <Connection xsi:type="ModbusConnectInfo">
    <Id>line1</Id>
    <Address>127.0.0.1</Address>
    <Port>502</Port>
    <SlaveId>1</SlaveId>
    <Endian>0</Endian>
    <TimeOut>5000</TimeOut>
    <ReConnectSeconds>2</ReConnectSeconds>
    <AutoGroupPolling>true</AutoGroupPolling>
    <MaxPollingGroupLength>32</MaxPollingGroupLength>
  </Connection>
  <Speed xsi:type="ModbusItemOfInt16" Name="Speed" Addr = "0" />
  <Counts xsi:type="ModbusArrayOfInt16" Addr = "10">
    <DataItem Name="A" />
    <DataItem Name="B" />
  </Counts>
</Line>
```

`Speed` 和 `Counts` 对应 `Line` 的属性名。数组按 `DataItem` 的数量和顺序确定长度与索引。只有一个连接时可以省略 `ConnectionId`。配置多台设备时，每个 `Connection` 要有唯一的 `Id`，并在每个顶层点位和数组上写明 `ConnectionId="line1"`。Id 区分大小写，子项跟随数组。

## 4. 对照设备设置并读取

`Address` 填数字 IP 地址，`Port` 填服务器监听端口。`SlaveId` 是字符串形式的单元标识，须能解析成一个字节。经过网关时应核对实际站号。

| C# 类型 | 访问区域 | 每个值的长度 |
| --- | --- | --- |
| `bool` | 线圈 | 1 位 |
| `short`、`ushort` | 保持寄存器 | 1 个寄存器 |
| `int`、`float` | 保持寄存器 | 2 个寄存器 |
| `double` | 保持寄存器 | 4 个寄存器 |
| `string` | 保持寄存器，仅单点 | `Length` 个寄存器，UTF-8 |

`Addr` 填 0 到 65535 的十进制协议偏移。若手册把第一个保持寄存器标成 40001，且其偏移为 0，应填 `"0"`。请确认整个区间都可访问。`new ModbusItem<bool> { Addr = "0" }` 访问线圈 0。此驱动未提供离散输入、输入寄存器或 `uint` 点位。

- `Endian` 设置多寄存器数值的字序。默认 `0` 为低字在前，`1` 为高字在前。以 `int` 值 `0x11223344` 为例，两个寄存器依次为 `3344 1122` 或 `1122 3344`（十六进制）。旧版本升级后请用已知值核对数组和 double 的字序。C# 枚举在 `MasterServer.Lib.Plc.Modbus.Api.ModbusEndian` 下，分别为 `LittleEndian` 和 `BigEndian`。
- `new ModbusItem<string> { Addr = "20", Length = 4 }` 预留 8 字节，写入前按 UTF-8 字节数检查长度，短字符串剩余位置补零。
- 驱动关闭了自动重发。长数组会分段。单次最多读写 100 个寄存器、读 2000 个线圈或写 1968 个线圈。跨段数据可能来自不同扫描周期。

确认使用已授权的测试设备和可读地址，修改当前生效的代码或 XML。以下两条命令分别执行一次读取和约 10 秒的速度轮询。

```bash
dotnet run -- --read
dotnet run -- --watch
```

- `TryRead` 返回 false 时忽略输出值。`ReadAsync()` 在读取失败时抛出异常。`Samples` 提供每轮结果，失败不会把最后一个有效值改成零。
- 只关心数值变化时订阅 `speed.DataChanged`。轮询时数组变化事件的 `NewArray` 是完整快照，`ChangedIndexes` 是变动下标。`counts["A"].Data` 是已读缓存。
- `TimeOut` 以毫秒为单位，`ReConnectSeconds` 以秒为单位。连接失败后由之后的访问触发重连。复用连接对象，轮询中的同步读操作可能需要等到超时才能结束。单独停止点位用 `await speed.StopPollingAsync()`，关闭整套配置用 `await line.StopAsync()`。

### 多点订阅怎样减少请求

按同一连接、站号、数据区、类型和刷新要求划分连续可读段。假设有 500 个相邻的 `short`，每个占一个保持寄存器。100 组各读 5 个需要 100 次请求，5 组各读 100 个只需 5 次。一个 500 项数组也会分成 5 次请求，整次读取期间占用会话，任一段失败时本轮数组读取失败。设备允许的长度更小时请缩小数组。不同站号、线圈与寄存器、不可读间隔要分开。

在上面的示例中，只对 `counts` 调用 `StartPolling`，需要 A 的数值变化时订阅 `counts["A"].DataChanged`。每轮采样和质量用 `counts.Samples`。2.3.0 和关闭自动分组的 2.5.1 会分别读取各个单点或数组。

## 5. 写入与排错

**写入会改变设备数据。** 仅在隔离台架上确认点位可写、值域和设备状态后，才将下面的调用放入示例的 `try` 内。示例程序本身没有写入分支。

- 单点写入用 `speed.Write((short)120)`，数组写入用 `counts.Write(new short[] { 10, 20 })`。数组可从起始地址写入 1 到 Length 个值。
- 检查布尔返回值并处理通信异常。超时或失败时可能已有部分数据生效，先读回核对，再决定是否重试。
- 连接超时先检查 IP、端口和网关。能连上但寄存器值不对，依次检查站号、地址基准、类型和字序。
- XML 提示类型未知时，核对模块名 `Modbus`、`xsi:type` 的大小写以及实际安装的包。泛型 `short` 对应 `Int16`，`float` 对应 `Single`，`bool` 对应 `Boolean`。

---

维护者 [dengjianhua](https://github.com/22Eric) · [NuGet](https://www.nuget.org/packages/MasterServer.Lib.Plc.Modbus) · [私下报告安全问题](https://www.nuget.org/packages/MasterServer.Lib.Plc.Modbus/ContactOwners)
