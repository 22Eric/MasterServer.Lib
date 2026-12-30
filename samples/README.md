# 离线示例

以下命令在仓库根目录运行。只需要 .NET 8 SDK 和运行时，首次构建需要还原依赖。两个程序都不连接设备。

## 观察一次通信失败

```bash
dotnet run --project samples/PlcSimulation
```

[PlcSimulation](PlcSimulation/Program.cs) 用内存计数器实现 `DataItem<int>`。第一次用 `ReadResult()` 手动读取返回 1，轮询时模拟一次超时，缓存仍为 1。下一次采样读到 3 后停止。程序会检查这三个结果，未按预期恢复或等待超过五秒会以失败退出。

## 绑定驱动 XML

```bash
dotnet run --project samples/PlcConfig -- S7Net
dotnet run --project samples/PlcConfig -- Modbus
dotnet run --project samples/PlcConfig -- ModbusRtu
dotnet run --project samples/PlcConfig -- Mc
```

[PlcConfig](PlcConfig/Program.cs) 默认选择 S7Net。程序从输出目录的 [config](PlcConfig/config) 中加载对应 XML，调用 `PlcConfig.LoadFile<Line>(path, module)` 注册模块、反序列化、离线校验并绑定一个速度点和两个计数项。S7Net 应显示速度地址 2、计数项 2 个。RTU 的串口名只是占位值，程序不会打开串口。未知参数或多余参数会返回退出码 2。

四份模板都显式设置了自动分组。默认输出包含 `AutoGroupPolling=True，MaxPollingGroupLength=32`。程序只显示加载结果，不启动轮询。可在副本中删除两项，观察旧配置的 `False / 0`。只删除长度时会得到 `True / 0`，表示继续分组并沿用驱动上限。详见[长度单位和回退](../docs/PLC-04-XML.md)。

可以修改源 XML 的 `Speed` 地址后重新运行，观察校验结果。比如将 S7 的数字偏移改成 `DB1.DBW2`，可在 `PlcConfigException.Errors` 中找到 `Speed.Addr`。成功只说明已检查的参数和点位关系符合要求，实际设备的地址范围、字序与权限还需单独验证。

## 使用 NuGet 正式版

默认通过项目引用运行源码。要使用 NuGet 上的 PLC 2.5.0，可在仓库根目录执行以下命令。请确保 NuGet.org 可用且没有配置同名同版本的本地包。

```bash
dotnet run --project samples/PlcSimulation -p:PlcPackageVersion=2.5.0
dotnet run --project samples/PlcConfig -p:PlcPackageVersion=2.5.0 -- S7Net
```

运行 `python -B eng/verify_plc.py` 可用源码和本地打包结果分别运行测试与示例。要同时复核下载的九个正式包，按[维护指南](../CONTRIBUTING.md)添加 `--published-source`。复验 PLC 2.2.1 时请使用[当时的示例](https://github.com/22Eric/MasterServer.Lib/tree/6f268ca1b0ac8d908bf3a078e4b5d1c34cc9da0a/samples)。
