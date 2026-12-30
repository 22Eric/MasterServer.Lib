# PLC 2.5.0 接口兼容与迁移指南

从 2.4.1 升级时，已有调用可以保留。2.5.0 不新增废弃警告、不调整可见性、不删除成员。五个 PLC 包中标有【兼容】的 15 个声明里，2 个 MC 入口保留供 SDK 用户使用，10 个同步读取声明建议业务代码按需迁移，3 个重复的长度查询列为未来废弃候选。下文按声明计数，继承的成员不重复计算。

## 用户现在能看到哪些推荐

下表按[2.4.1 正式包](NUGET-BASELINE.md)内的 README 和 XML 智能提示核对。2.5.0 一栏记录随包说明和后续安排。推荐用法可以先采用，旧入口是否废弃将在后续阶段单独决定。

| 使用场景 | 推荐入口 | 2.4.1 已提供的指引 | 2.5.0 文档与后续安排 |
| --- | --- | --- | --- |
| 单点、数组同步读取 | `ReadResult()`、`ReadResult(connection)` | 五包 README 含示例，10 个旧 `Read` 声明的 XML 提示指向对应重载 | [核心库](../MasterServer.Lib.Plc/README.md)列出对应关系。保留旧调用，后续评估业务调用与驱动重写的影响。 |
| 只需建立 MC 会话或显示帧名 | `EnsureConnected(connection)`、`GetRequestFrameName()` | MC README 和 XML 提示均已推荐 | [MC](../MasterServer.Lib.Plc.Mc/README.md)沿用推荐。需要客户端或帧枚举时保留旧方法。 |
| 判断缓存新鲜度或轮询质量 | `GetState()`、`GetStates()` | 尚无这两个接口。轮询可查看 `Samples` 和成功样本的 `ReadCompletedAt` | [点位状态与读回](../MasterServer.Lib.Plc/README.md#点位状态与读回)新增推荐。读取缓存仍用 `Data`，不列为废弃候选。 |
| 查询 Modbus 转换器的寄存器数 | `GetLength()` | 三个旧方法的 XML 提示已指向 `GetLength`，README 未逐项说明旧名 | [TCP](../MasterServer.Lib.Plc.Modbus/README.md) 和 [RTU](../MasterServer.Lib.Plc.ModbusRtu/README.md) 补充迁移说明。三个候选逐项待定。 |

## 保留

| 入口 | 保留理由和选用条件 |
| --- | --- |
| `McConnector.Connect(ConnectInfo)` | 需要 McpX 客户端时保留。只需建连可用 `McConnector.Instance.EnsureConnected(connection)`，该方法不返回客户端。请勿释放会话共享的客户端。 |
| `McConnectInfo.ResolveRequestFrame()` | SDK 调用需要帧枚举时保留。仅展示或记录帧名可用 `GetRequestFrameName()`，返回字符串 `E3` 或 `E4`。 |

两个方法维持已有的 `EditorBrowsable(Never)`。另有下列常用入口仍有独立用途，继续保留。

| 入口 | 用途与边界 |
| --- | --- |
| 单点及数组的 `TryRead(out value)`、`TryRead(connection, out value)`、`ReadAsync()` | 只看读数是否成功或需要异步等待。无显式连接的 `TryRead` 在解析连接时仍可能抛异常。等待异步任务时要处理异常。 |
| `DataItem<T>.Data`、单点及数组的 `Write` 重载 | 读取缓存、发起写入。2.5.0 的 `GetState()` 和 `GetStates()` 可查询最近成功读数、轮询结果与写后读回，不发起 I/O。写入成功或读回匹配都不能证明设备已执行动作。 |
| `StartPolling`、`DataChanged`、`Samples`、`PollingQualityChanged` | 分别用于开始轮询、值变化、逐轮结果、质量变化。同值恢复时只订阅值变化可能漏掉恢复。 |
| `StopPolling()`、`StopPollingAsync()`、`BasePlcConfig.StopAsync()` | 分别用于请求停止、等待节点停止、等待配置停止。切换配置前在回调外等待停止完成。 |
| `Installer.Install`、`Installer.ExtraXmlTypes`、`BasePlcConfig.InitializeArrayNodes()` | 支持手工 XML 反序列化、代码配置和绑定。标准文件和流优先用 `PlcConfig.LoadFile<T>` 和 `Load<T>`，默认执行完整校验。旧 XML 缺省规则见[按连接迁移](PLC-04-XML.md)。 |
| 单点及数组的 `ReadChecked(ConnectInfo)`、`Read(ConnectInfo)` | 保留驱动扩展契约。调用方更换读取方法无需驱动删除重写。 |

## 推荐替换业务调用

以下 10 个声明均保留。选择相同连接来源的 `ReadResult` 重载，避免在多连接场景读错设备。Modbus TCP 和 RTU 共用 Modbus 点位类型。

| 现有声明 | 推荐调用 | 原调用的失败表现 |
| --- | --- | --- |
| `DataItem<T>.Read()`、`ArrayNode<T>.Read()` | `ReadResult()` | 先解析绑定，失败可抛异常。解析成功后由具体驱动读取。 |
| `DataItem<T>.Read(ConnectInfo)`、`ArrayNode<T>.Read(ConnectInfo)` | `ReadResult(connection)` | 前者是虚方法，后者是抽象方法。具体行为取决于重写。 |
| `McItem<T>.Read(ConnectInfo)`、`S7Item<T>.Read(ConnectInfo)`、`ModbusItem<T>.Read(ConnectInfo)` | `ReadResult(connection)` | 可能返回 `default(T)`，与有效零值或 false 混淆。 |
| `McArray<T>.Read(ConnectInfo)` | `ReadResult(connection)` | 可能返回空数组。 |
| `S7Array<T>.Read(ConnectInfo)`、`ModbusArray<T>.Read(ConnectInfo)` | `ReadResult(connection)` | 读取失败可抛异常。原来在 catch 中的日志、报警或重试要放到失败分支。 |

### 迁移示例

在已绑定的单点和使用显式连接的数组上分别读取一次。原来依赖异常传播的调用方可沿用下面的抛出策略，也可直接处理 `Failure` 和 `Error`。

```csharp
using System;
using MasterServer.Lib.Plc;

static class ReadExample
{
    public static short ReadSpeed(DataItem<short> speed)
    {
        var result = speed.ReadResult();
        if (!result.IsSuccess)
            throw new InvalidOperationException($"速度读取失败，{result.Failure}", result.Error);
        return result.Value;
    }

    public static short[] ReadCounts(ArrayNode<short> counts, ConnectInfo connection)
    {
        var result = counts.ReadResult(connection);
        if (!result.IsSuccess)
            throw new InvalidOperationException($"计数读取失败，{result.Failure}", result.Error);
        return result.Value;
    }
}
```

- `ReadResult` 增加读取前校验，可区分绑定、配置、可识别的超时和其他通信错误。失败时忽略 `Value`。示例包装了原异常，依赖特定异常类型的调用方应按 `Failure` 和 `Error` 分别处理。
- 旧代码若写成 `point.Read(conn: device)`，改用 `point.ReadResult(connection: device)`。直接传位置参数也可避免形参名差异。
- **自定义驱动先验证失败路径。** [单点](../MasterServer.Lib.Plc/DataItem.cs)和[数组](../MasterServer.Lib.Plc/ArrayNode.cs)的 `ReadResult` 通过 `ReadChecked(connection)` 读取。基类默认转给 `Read(connection)`，不会调用派生类单独重写的无参 `Read()`。如果驱动吞掉异常并返回零或空数组，结果仍可能显示成功。应在 `ReadChecked` 失败时抛出异常，并单独测试有效零值、通信失败和恢复。保留旧 `Read` 的返回约定。

## 后续废弃评审清单

[Modbus 转换器](../MasterServer.Lib.Plc.Modbus/DataConvert)中的三个无参方法均返回 `ushort`，可直接使用同一内置实例的 `GetLength()`。通过 `IDataConverter` 调用时也统一用 `GetLength()`。

| 候选成员 | 替代成员 | 两个方法返回的寄存器数 | 废弃决定 |
| --- | --- | --- | --- |
| `BoolConvert.GetDataLength()` | `BoolConvert.GetLength()` | 1 | 待评审，继续支持 |
| `FloatConvert.GetDataLength()` | `FloatConvert.GetLength()` | 2 | 待评审，继续支持 |
| `IntConvert.GetDataLength()` | `IntConvert.GetLength()` | 2 | 待评审，继续支持 |

**兼容窗口建议**　整个 2.5.x 保留现有调用且不新增警告。下一阶段先核查三个候选的外部引用、按名称反射和严格编译影响，再决定哪些继续保留、哪些进入废弃流程。同步读取还需验证第三方驱动重写，MC 还需确认 SDK 返回类型有无等价替代。

后续按成员更新本页，记录评审版本、结论、理由和迁移示例。若决定加入警告，再注明生效版本和过渡期，并同步随包 README 与 XML 提示。删除另作主版本评审，目前没有移除日期。

## 验证范围

在 .NET 8 独立项目中启用 `TreatWarningsAsErrors`，分别使用 2.4.1 正式包和本地候选包编译相同的 15 个旧声明调用、推荐入口和自定义驱动。两组均零警告，离线核对了三个转换器、两种 MC 帧名、绑定失败、有效零值、超时与数组分派。两个版本使用独立的 NuGet 缓存。新增状态查询只在候选包上编译。

[文档测试](../MasterServer.Lib.Plc.Tests/ApiDocumentationTests.cs)检查推荐链接和既有特性。以上结果仅覆盖所测调用方式，未覆盖所有外部驱动、反射调用、旧版 .NET Framework 宿主或真实设备。
