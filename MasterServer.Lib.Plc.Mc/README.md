# MasterServer.Lib.Plc.Mc

**三菱 MC 协议客户端 · 2.5.1 · .NET Standard 2.0**

**2.5.1 修复**　数组在进入会话前复制输入，发送数据与成功记录使用同一份副本。写入前缀只记录对应位置，保留已有缓存。轮询回调里单读子项不会影响父数组首次有效读回的判断。

分组轮询按点位恢复启动时的执行上下文。同一段的 `Samples` 共享主机读取结束时间 `ReadCompletedAt`，`Timestamp` 仍表示逐点创建样本的时间。

**2.5.0 点位状态与读回**　配套使用同版本核心库和驱动，可用 `point.GetState()` 或 `array.GetStates()` 查看最近成功读数、轮询质量及写入记录。`GetFreshness(TimeSpan.FromSeconds(3))` 按最近成功读取时间判断是否已满 3 秒。MC 单点写成功会更新缓存，数组写成功保留原缓存。写后 `WriteReadback` 为 `Pending`，同一连接和原节点首次有效读回后才比较结果，无额外通信。读回相等无法证明设备已执行动作。

## 多点订阅与模板默认值

下方新建连接的 C# 和 XML 示例都显式开启自动分组并限长 32。直接构造连接或加载旧 XML 时，缺少开关仍为 `false`，缺少长度仍为 `0`。加载已有文件时保留原设置。

如需迁移已有单连接配置 `line`，先核对设备可读范围，在首次 `StartPolling` 前设置以下两项。临时回退时先停止轮询，再把开关设为 `false`。

```csharp
var connection = line.Connection[0];
connection.AutoGroupPolling = true;
connection.MaxPollingGroupLength = 32;
```

32 表示每段最多 32 个 D 字或 32 个 M 位。请按设备上限调整。使用 XML 时，在目标 `<Connection>` 内配置以下两项。

```xml
<AutoGroupPolling>true</AutoGroupPolling>
<MaxPollingGroupLength>32</MaxPollingGroupLength>
```

TCP 二进制帧下，同一连接、相同类型和周期的连续 D 区数值或 M 区布尔位可合并。每段最多 500 字或 500 位，Int32 和 Single 各占 2 字，Double 占 4 字。其他软元件、字符串、ASCII 和 UDP 仍走原读取路径。请确认机型允许整段访问。

在连接内设置 `<MaxPollingGroupLength>128</MaxPollingGroupLength>`，每段最多 128 个 D 字或 128 个 M 位，连续 500 个 D 字分 4 段。零或省略时沿用驱动上限，不能通过该设置提高驱动上限。单个数组本身过长时请手动拆分。

启用自动分组时，同一连接上的分段读取与手动读写按入队顺序执行。已开始的通信不会被打断。

共享读取失败时，该段成员本轮均报告失败并保留上次成功值。修改连接、点表或开关前，请先等待轮询停止，再重新启动。

## 配置与读写

本包附带中文 XML 智能提示。预连接用 EnsureConnected，查看帧名用 GetRequestFrameName。旧的 Connect 和 ResolveRequestFrame 仍可调用。

使用 `PlcConfig.LoadFile<Line>("line.xml", "Mc")` 可以一步加载、校验并绑定点位。默认离线检查端口、帧类型、软元件前缀、编号格式及读取长度。D 和 M 使用十进制编号，具体设备范围由 SDK 与 PLC 决定。配置错误见 `PlcConfigException.Errors` 的 Path 和 Message。代码构造的对象可先调用 `line.Validate()`。手动注册、显式连接、原读写入口继续可用。数组用 `line.Counts.ReadResult()`，只有成功时才使用 Value。

按软元件地址读取或写入位、字、连续数组和字符串。以下使用 3E 二进制帧和 TCP。

## 1. 安装

在装有 .NET 8 SDK 的终端中新建控制台项目。保留模板的隐式 using 和顶级语句。

```bash
dotnet new console -n McDemo -f net8.0
cd McDemo
dotnet add package MasterServer.Lib.Plc.Mc --version 2.5.1
```

本版依赖 PLC 核心库和 McpX 0.13.0。已有项目只需执行最后一条命令。若已直接引用 PLC 核心库，请同步升级到 2.5.1。

### 从 2.2.0 升级到 2.5.1

本版依赖 [McpX 0.13.0](https://www.nuget.org/packages/McpX/0.13.0)。原有 XML、点位、数组和轮询调用不变。正常读写会自动建立连接。如果只想提前建立会话或查看规范化的帧名称，可以在下方示例的 `--read` 分支中、第一次读取前加入以下代码。2.2.0 尚无这两个方法。

```csharp
var mc = (McConnectInfo)line.Connection[0];
Console.WriteLine(mc.GetRequestFrameName()); // E3 或 E4，不改写原配置
McConnector.Instance.EnsureConnected(mc);   // 失败时抛出异常
```

连接由配置管理，继续用 `line.StopAsync()` 关闭。建立会话不能证明设备可响应，仍需检查实际读取结果。旧方法 `Connect` 和 `ResolveRequestFrame` 保留签名，在支持 EditorBrowsable 的编辑器中隐藏。请勿单独释放旧入口返回的共享客户端。

若直接引用 McpX，请检查版本锁定并重新编译依赖旧 SDK 的项目。0.13.0 改变了客户端构造函数和部分 `Request`、`RequestAsync` 签名。只替换旧应用目录中的 McpXLib.dll 可能导致运行时找不到方法。当前驱动使用 Q 系列默认值，不启用多块访问。

## 2. 先在本机验证配置

把下面的代码完整替换到 `Program.cs`。没有 `line.xml` 时使用代码中的参数。默认运行只绑定点位，不连接设备，也不写入。示例读取 D200 的速度和 D210、D211 的两个计数值。

```csharp
using MasterServer.Lib.Plc;
using MasterServer.Lib.Plc.Mc;

bool fromXml = File.Exists("line.xml");
var line = fromXml ? PlcConfig.LoadFile<Line>("line.xml", "Mc") : new Line
{
    Connection = new()
    {
        new McConnectInfo
        {
            Id = "line1", TimeOut = 5000, ReConnectSeconds = 2,
            AutoGroupPolling = true, MaxPollingGroupLength = 32,
            Address = "127.0.0.1", Port = 6000, RequestFrame = "E3",
            IsAscii = false, IsUdp = false
        }
    },
    Speed = new McItem<short> { Name = "Speed", Addr = "D200" },
    Counts = new McArray<short>
    {
        Addr = "D210",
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

在项目目录执行 `dotnet run`，应看到 `配置就绪，速度地址 D200，计数项 2 个`。这一步只确认对象能绑定，无法判断地址是否存在或设备是否在线。

## 3. 改用 XML 配置

可选。在运行命令的工作目录新建 `line.xml`，复制以下内容后再次执行 `dotnet run`。程序优先使用该文件。发布程序时请随应用部署它，或自行改用固定路径。

```xml
<Line xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
  <Connection xsi:type="McConnectInfo">
    <Id>line1</Id>
    <Address>127.0.0.1</Address>
    <Port>6000</Port>
    <RequestFrame>E3</RequestFrame>
    <IsAscii>false</IsAscii>
    <IsUdp>false</IsUdp>
    <TimeOut>5000</TimeOut>
    <ReConnectSeconds>2</ReConnectSeconds>
    <AutoGroupPolling>true</AutoGroupPolling>
    <MaxPollingGroupLength>32</MaxPollingGroupLength>
  </Connection>
  <Speed xsi:type="McItemOfInt16" Name="Speed" Addr = "D200" />
  <Counts xsi:type="McArrayOfInt16" Addr = "D210">
    <DataItem Name="A" />
    <DataItem Name="B" />
  </Counts>
</Line>
```

`Speed` 和 `Counts` 对应 `Line` 的属性名。数组按 `DataItem` 的数量和顺序确定长度与索引。只有一个连接时可以省略 `ConnectionId`。配置多台设备时，每个 `Connection` 要有唯一的 `Id`，并在每个顶层点位和数组上写明 `ConnectionId="line1"`。Id 区分大小写，子项跟随数组。

## 4. 对照设备设置并读取

设备侧应已配置对应的 MC 通信通道。将 IP 和端口替换为实际值，6000 只是示例。

| 设置 | 可选值与含义 |
| --- | --- |
| `RequestFrame` | 默认 `E3`，也接受 `3E`。4E 帧填 `E4` 或 `4E` |
| `IsAscii` | `false` 为二进制，`true` 为 ASCII |
| `IsUdp` | `false` 为 TCP，`true` 为 UDP |
| `TimeOut` | 0 按 5000 毫秒处理，最大 65535 毫秒 |
| `Password` | 设备要求时在运行时提供，避免将口令写入随包分发的配置 |

- `Addr` 写软元件前缀和编号，例如 `new McItem<bool> { Addr = "M100" }`、`new McItem<float> { Addr = "D220" }`。前缀须在 McpX 支持的范围内。
- 单点和数组可选 `bool`、`short`、`ushort`、`int`、`uint`、`float`、`double`。D 区的 `short` 和 `ushort` 各用 1 字，`int`、`uint`、`float` 各用 2 字，`double` 用 4 字。D220 上的一个 float 会占用 D220 和 D221。
- 同一软元件区内连续、同类型的值可按相同刷新要求组成数组。只启动数组轮询，子项可分别订阅 `DataChanged`，本轮质量看数组的 `Samples`。批量点数请按目标机型、帧格式和访问单位核对。
- 字符串用 `new McItem<string> { Addr = "D230", Length = 8 }`。`Length` 按字计，此处是 16 字节。按 Shift_JIS 编码，允许恰好填满。短串和空串用零补齐整个配置区，请确保已为该点独占预留全部字。超长、无法编码或含空字符的输入返回 `false`，不发送请求、不更新缓存。
- 2.4.1 在校验及读写前检查 D、M 的完整范围，起止编号须在 0 至 16777215 内。数组即使只写前几个元素，也要保证整个配置合法。越界时 `ReadResult` 报告 `Configuration`，轮询报告失败并保留缓存，写入返回 `false`。机型和帧格式可能另有限制。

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
- 超时时先对照设备的帧类型、端口、TCP/UDP 和编码模式。IsConnected() 只反映当前会话状态，设备是否能响应要用实际读取验证。
- XML 提示类型未知时，核对模块名 `Mc`、`xsi:type` 的大小写以及实际安装的包。泛型 `short` 对应 `Int16`，`float` 对应 `Single`，`bool` 对应 `Boolean`。

---

维护者 [dengjianhua](https://github.com/22Eric) · [NuGet](https://www.nuget.org/packages/MasterServer.Lib.Plc.Mc) · [私下报告安全问题](https://www.nuget.org/packages/MasterServer.Lib.Plc.Mc/ContactOwners)
