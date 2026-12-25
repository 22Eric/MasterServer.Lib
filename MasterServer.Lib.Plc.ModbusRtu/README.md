# MasterServer.Lib.Plc.ModbusRtu

**Modbus RTU 串口主站 · 2.2.1 · .NET Standard 2.0**

### 2.3.0 候选版（尚未发布）

以下新用法需要同版驱动和核心库的源码或本地包。下文完整示例和安装命令仍适用于 NuGet 2.2.1。

候选包附带中文 XML 智能提示。例如 SlaveId 提示站号范围，Parity 和 StopBits 提示可选值。点位由同版 Modbus 包提供。

沿用下文的 `Line` 和 `line.xml` 时，可将 XML 加载与绑定两步合并。加载成功后无需再次调用 `InitializeArrayNodes()`。**仅在获准访问的测试设备上执行读取**。

```csharp
var line = PlcConfig.LoadFile<Line>("line.xml", "ModbusRtu");
try
{
    var result = line.Speed.ReadResult();
    if (result.IsSuccess)
        Console.WriteLine(result.Value);
    else
        Console.Error.WriteLine($"{result.Failure} {result.Error?.Message}");
}
finally { await line.StopAsync(); }
```

加载默认离线检查站号 1 至 247、串口名、波特率、数据位、校验位、停止位及完整读取范围。校验不会打开串口。配置错误见 `PlcConfigException.Errors` 的 Path 和 Message。代码构造的对象可先调用 `line.Validate()`。手动注册、显式连接、原读写入口继续可用。数组用 `line.Counts.ReadResult()`，只有成功时才使用 Value。

通过串口访问 Modbus 从站。连接参数由本包提供，点位、数组和字序设置沿用 Modbus 包。

## 1. 安装

在装有 .NET 8 SDK 的终端中新建控制台项目。保留模板的隐式 using 和顶级语句。

```bash
dotnet new console -n ModbusRtuDemo -f net8.0
cd ModbusRtuDemo
dotnet add package MasterServer.Lib.Plc.ModbusRtu --version 2.2.1
```

NuGet 会一并还原 NModbus.Serial 3.0.83、`MasterServer.Lib.Plc.Modbus` 和 PLC 核心库。 已有项目只需执行最后一条命令。若已直接引用 PLC 核心库，请同步升级到 2.2.1。

## 2. 先在本机验证配置

把下面的代码完整替换到 `Program.cs`。没有 `line.xml` 时使用代码中的参数。默认运行只绑定点位，不连接设备，也不写入。示例读取保持寄存器偏移 0 的速度和偏移 10、11 的两个计数值。

```csharp
using System.Xml.Serialization;
using MasterServer.Lib.Plc;
using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.ModbusRtu;

var line = File.Exists("line.xml") ? LoadXml("line.xml") : new Line
{
    Connection = new()
    {
        new ModbusRtuConnectInfo
        {
            Id = "line1", TimeOut = 5000, ReConnectSeconds = 2,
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

line.InitializeArrayNodes();
using var speed = line.Speed ?? throw new InvalidDataException("缺少 Speed");
using var counts = line.Counts ?? throw new InvalidDataException("缺少 Counts");
Console.WriteLine($"配置就绪，速度地址 {speed.Addr}，计数项 {counts.Length} 个");

try
{
    if (args is ["--read"])
    {
        if (!speed.TryRead(out var value))
            throw new IOException("速度读取失败，请检查连接和地址");
        Console.WriteLine($"速度 = {value}");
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

static Line LoadXml(string path)
{
    Installer.Install("ModbusRtu");
    var types = Installer.ExtraXmlTypes.Distinct().ToArray();
    var serializer = new XmlSerializer(typeof(Line), types);
    using var file = File.OpenRead(path);
    return (Line)serializer.Deserialize(file)!;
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
- XML 提示类型未知时，核对 `Installer.Install("ModbusRtu")`、`xsi:type` 的大小写以及实际安装的包。泛型 `short` 对应 `Int16`，`float` 对应 `Single`，`bool` 对应 `Boolean`。

---

维护者 [dengjianhua](https://github.com/22Eric) · [NuGet 2.2.1](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu/2.2.1) · [私下报告安全问题](https://www.nuget.org/packages/MasterServer.Lib.Plc.ModbusRtu/2.2.1/ContactOwners)
