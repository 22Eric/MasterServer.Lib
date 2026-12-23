# 离线示例

以下命令在仓库根目录运行。只需要 .NET 8 SDK 和运行时，首次构建需要还原依赖。两个程序都不连接设备。

## 观察一次通信失败

```bash
dotnet run --project samples/PlcSimulation
```

[PlcSimulation](PlcSimulation/Program.cs) 用内存计数器实现 `DataItem<int>`。第一次手动读取返回 1，轮询时模拟一次超时，缓存仍为 1。下一次采样读到 3 后停止。程序会检查这三个结果，未按预期恢复或等待超过五秒会以失败退出。

## 绑定驱动 XML

```bash
dotnet run --project samples/PlcConfig -- S7Net
dotnet run --project samples/PlcConfig -- Modbus
dotnet run --project samples/PlcConfig -- ModbusRtu
dotnet run --project samples/PlcConfig -- Mc
```

[PlcConfig](PlcConfig/Program.cs) 默认选择 S7Net。程序从输出目录的 [config](PlcConfig/config) 中加载对应 XML，注册模块、反序列化并绑定一个速度点和两个计数项。S7Net 应显示速度地址 2、计数项 2 个。RTU 的串口名只是占位值，程序不会打开串口。未知参数或多余参数会返回退出码 2。

可以修改源 XML 的 `Speed` 地址后重新运行，观察绑定结果。成功只说明类型和点位关系符合样例，实际设备的地址范围、字序与权限还需单独验证。

## 从已发布包运行

项目默认引用源码。以下命令改用 NuGet 精确版本，适用于未配置同名本地包源的环境。

```bash
dotnet run --project samples/PlcSimulation -p:PlcPackageVersion=2.2.0
dotnet run --project samples/PlcConfig -p:PlcPackageVersion=2.2.0 -- S7Net
```

要区分同版本的本地包与线上包，可按[维护指南](../CONTRIBUTING.md)使用独立缓存进行验证。
