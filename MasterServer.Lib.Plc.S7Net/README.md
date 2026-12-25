# MasterServer.Lib.Plc.S7Net

**西门子 S7 客户端 · 2.2.1 · .NET Standard 2.0**

### 2.3.0 候选版（尚未发布）

以下新用法需要同版驱动和核心库的源码或本地包。下文完整示例和安装命令仍适用于 NuGet 2.2.1。

候选包附带中文 XML 智能提示。例如 DB、Addr 与 BitAdr 的提示分别说明数据块编号、字节偏移和布尔位偏移。

沿用下文的 `Line` 和 `line.xml` 时，可将 XML 加载与绑定两步合并。加载成功后无需再次调用 `InitializeArrayNodes()`。**仅在获准访问的测试设备上执行读取**。

```csharp
var line = PlcConfig.LoadFile<Line>("line.xml", "S7Net");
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

加载默认离线检查CPU、机架、槽号、DB 与数字字节偏移、位号及字符串长度。请拆分 DB 和 Addr，例如 DB="1" Addr="2"。配置错误见 `PlcConfigException.Errors` 的 Path 和 Message。代码构造的对象可先调用 `line.Validate()`。手动注册、显式连接、原读写入口继续可用。数组用 `line.Counts.ReadResult()`，只有成功时才使用 Value。

按存储区、数据块号和字节偏移读写西门子 PLC。下面以 S7-1200 的 DB1 为例。

## 1. 安装

在装有 .NET 8 SDK 的终端中新建控制台项目。保留模板的隐式 using 和顶级语句。

```bash
dotnet new console -n S7NetDemo -f net8.0
cd S7NetDemo
dotnet add package MasterServer.Lib.Plc.S7Net --version 2.2.1
```

NuGet 会一并还原 PLC 核心库和 S7netplus 0.20.0。 已有项目只需执行最后一条命令。若已直接引用 PLC 核心库，请同步升级到 2.2.1。

## 2. 先在本机验证配置

把下面的代码完整替换到 `Program.cs`。没有 `line.xml` 时使用代码中的参数。默认运行只绑定点位，不连接设备，也不写入。示例读取 DB1 的一个 INT 和两个连续 INT。

```csharp
using System.Xml.Serialization;
using MasterServer.Lib.Plc;
using MasterServer.Lib.Plc.S7Net;

var line = File.Exists("line.xml") ? LoadXml("line.xml") : new Line
{
    Connection = new()
    {
        new S7ConnectInfo
        {
            Id = "line1", TimeOut = 5000, ReConnectSeconds = 2,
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
    Installer.Install("S7Net");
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

## 5. 写入与排错

**写入会改变设备数据。** 仅在隔离台架上确认点位可写、值域和设备状态后，才将下面的调用放入示例的 `try` 内。示例程序本身没有写入分支。

- 单点写入用 `speed.Write((short)120)`，数组写入用 `counts.Write(new short[] { 10, 20 })`。可写入数组前缀。布尔数组逐位写入，跨字节后从下一字节的第 0 位继续。
- 检查布尔返回值并处理通信异常。超时或失败时可能已有部分数据生效，先读回核对，再决定是否重试。
- 能连接但读不到数据时，检查 CPU 与槽位、DB 访问权限、绝对偏移和长度。读取字符串时核对 PLC 中声明的最大长度。
- XML 提示类型未知时，核对 `Installer.Install("S7Net")`、`xsi:type` 的大小写以及实际安装的包。泛型 `short` 对应 `Int16`，`float` 对应 `Single`，`bool` 对应 `Boolean`。

---

维护者 [dengjianhua](https://github.com/22Eric) · [NuGet 2.2.1](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net/2.2.1) · [私下报告安全问题](https://www.nuget.org/packages/MasterServer.Lib.Plc.S7Net/2.2.1/ContactOwners)
