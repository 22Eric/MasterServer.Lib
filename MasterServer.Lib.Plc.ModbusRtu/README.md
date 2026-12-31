# MasterServer.Lib.Plc.ModbusRtu

**Modbus RTU 串口主站 · 2.5.1 · .NET Standard 2.0**

**2.5.1 修复**　读回核对串口、站号和字节序。数组写入的各分块与成功记录共用一份输入副本。请同时升级 Modbus、ModbusRtu 和核心库，旧 RTU 驱动缺少串口身份检查。

分组轮询按点位恢复启动时的执行上下文。同一段的 `Samples` 共享主机读取结束时间 `ReadCompletedAt`，`Timestamp` 仍表示逐点创建样本的时间。

**2.5.0 点位状态与读回**　配套使用同版本核心库和驱动，可用 `point.GetState()` 或 `array.GetStates()` 查看最近成功读数、轮询质量及写入记录。`GetFreshness(TimeSpan.FromSeconds(3))` 按最近成功读取时间判断是否已满 3 秒。Modbus RTU 写成功保留原缓存。写后 `WriteReadback` 为 `Pending`，同一连接和原节点首次有效读回后才比较结果，无额外通信。读回相等无法证明设备已执行动作。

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

同一串口连接实例和站号下，合并相同周期、相同类型的连续点位或数组。驱动上限为 100 个保持寄存器或 2,000 个线圈。500 个连续 Int16 单点按驱动上限读遍一次需传输 1,065 字节，仍需预留传输和应答时间。

按模板限长 32，500 个连续 Int16 单点需 16 帧，共 1,208 字节。零或省略时沿用驱动上限，不能通过该设置提高驱动上限。单个数组本身过长时请手动拆分。

启用自动分组时，同一连接上的分段读取与手动读写按入队顺序执行。已开始的通信不会被打断。

共享读取失败时，该段成员本轮均报告失败并保留上次成功值。修改连接、点表或开关前，请先等待轮询停止，再重新启动。

## 配置与读写

本包附带中文 XML 智能提示。例如 SlaveId 提示站号范围，Parity 和 StopBits 提示可选值。点位由同版 Modbus 包提供。

RTU 与 TCP 共用 Modbus 转换器。`BoolConvert`、`FloatConvert`、`IntConvert` 查询寄存器数时推荐使用 `GetLength()`。旧的 `GetDataLength()` 继续可用，是否废弃留待后续评审。

使用 `PlcConfig.LoadFile<Line>("line.xml", "ModbusRtu")` 可以一步加载、校验并绑定点位。默认离线检查站号 1 至 247、串口名、波特率、数据位、校验位、停止位及完整读取范围。校验不会打开串口。配置错误见 `PlcConfigException.Errors` 的 Path 和 Message。代码构造的对象可先调用 `line.Validate()`。手动注册、显式连接、原读写入口继续可用。数组用 `line.Counts.ReadResult()`，只有成功时才使用 Value。

通过串口访问 Modbus 从站。连接参数由本包提供，点位、数组和字序设置沿用 Modbus 包。

## 1. 安装

在装有 .NET 8 SDK 的终端中新建控制台项目。保留模板的隐式 using 和顶级语句。

```bash
dotnet new console -n ModbusRtuDemo -f net8.0
cd ModbusRtuDemo
dotnet add package MasterServer.Lib.Plc.ModbusRtu --version 2.5.1
```

NuGet 会一并还原 NModbus.Serial 3.0.83、`MasterServer.Lib.Plc.Modbus` 和 PLC 核心库。已有项目只需执行最后一条命令。若已直接引用 PLC 核心库，请同步升级到 2.5.1。

## 2. 先在本机验证配置

把下面的代码完整替换到 `Program.cs`。没有 `line.xml` 时使用代码中的参数。默认运行只绑定点位，不连接设备，也不写入。示例读取保持寄存器偏移 0 的速度和偏移 10、11 的两个计数值。

```csharp
using MasterServer.Lib.Plc;
using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.ModbusRtu;

bool fromXml = File.Exists("line.xml");
var line = fromXml ? PlcConfig.LoadFile<Line>("line.xml", "ModbusRtu") : new Line
{
    Connection = new()
    {
        new ModbusRtuConnectInfo
        {
            Id = "line1", TimeOut = 5000, ReConnectSeconds = 2,
            AutoGroupPolling = true, MaxPollingGroupLength = 32,
            PortName = "COM3", BaudRate = 19200, DataBits = 8,
            Parity = "None", StopBits = "One", SlaveId = "1"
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
  <Connection xsi:type="ModbusRtuConnectInfo">
    <Id>line1</Id>
    <PortName>COM3</PortName>
    <BaudRate>19200</BaudRate>
    <DataBits>8</DataBits>
    <Parity>None</Parity>
    <StopBits>One</StopBits>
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

把 `COM3` 换成系统中实际的串口名。示例为 19200 波特、8 数据位、无校验、1 停止位，站号 1。

- `BaudRate` 取正整数，`DataBits` 取 5 到 8，`SlaveId` 填字符串形式的站号 1 到 247。
- `Parity` 可填 `None`、`Odd`、`Even`、`Mark`、`Space`。`StopBits` 可填 `One`、`OnePointFive` 或 `Two`，也兼容旧写法 `One5`。全部参数必须与设备一致。
- 同一串口应由一个连接独占。避免多个配置或调试软件并发打开该端口。切换设备前先停止轮询并断开。
- 连续同类型值可由数组轮询，按子项订阅 `DataChanged`，按数组订阅 `Samples`。先按实际波特率、字符格式和每轮请求响应总字节数估算传输时间，再加上帧间隔、设备响应及回调耗时。串口带宽紧张时将变化慢的量单独分组并降低读取频率。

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

## 5. 写入与排错

**写入会改变设备数据。** 仅在隔离台架上确认点位可写、值域和设备状态后，才将下面的调用放入示例的 `try` 内。示例程序本身没有写入分支。

- 单点写入用 `speed.Write((short)120)`，数组写入用 `counts.Write(new short[] { 10, 20 })`。数组可从起始地址写入 1 到 Length 个值。
- 检查布尔返回值并处理通信异常。超时或失败时可能已有部分数据生效，先读回核对，再决定是否重试。
- 无法打开端口时检查端口名、访问权限和占用情况。能打开但无应答时，核对接线、波特率、校验位、停止位与站号。
- XML 提示类型未知时，核对模块名 `ModbusRtu`、`xsi:type` 的大小写以及实际安装的包。泛型 `short` 对应 `Int16`，`float` 对应 `Single`，`bool` 对应 `Boolean`。

---

维护者 [dengjianhua](https://github.com/22Eric) · [NuGet](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu) · [私下报告安全问题](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu/ContactOwners)
