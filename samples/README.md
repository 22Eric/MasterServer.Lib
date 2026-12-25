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

可以修改源 XML 的 `Speed` 地址后重新运行，观察校验结果。比如将 S7 的数字偏移改成 `DB1.DBW2`，可在 `PlcConfigException.Errors` 中找到 `Speed.Addr`。成功只说明已检查的参数和点位关系符合要求，实际设备的地址范围、字序与权限还需单独验证。

## 验证本地候选包或复现旧版

项目默认引用 2.3.0 候选源码。运行 `python -B eng/verify_plc.py` 可以分别用源码和独立缓存中的本地包运行测试及这两个示例。脚本不会发布包。

当前示例使用的新 API 尚未发布。若要直接消费已发布的 2.2.1，请在[发布源码 6f268ca](https://github.com/22Eric/MasterServer.Lib/tree/6f268ca1b0ac8d908bf3a078e4b5d1c34cc9da0a)中运行以下命令。

```bash
dotnet run --project samples/PlcSimulation -p:PlcPackageVersion=2.2.1
dotnet run --project samples/PlcConfig -p:PlcPackageVersion=2.2.1 -- S7Net
```

要区分同版本的本地包与线上包，可按[维护指南](../CONTRIBUTING.md)使用独立缓存进行验证。
