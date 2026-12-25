# MasterServer.Lib.Logging

**为类库接入宿主日志 · 2.1.1 · .NET Standard 2.0**

**2.1.2 候选版（尚未发布）**　随包提供中文 XML 智能提示，保留原有调用方式。下文安装命令仍使用已发布的 2.1.1。

用 `LogProvider.CreateLogger<T>()` 创建日志器。宿主退出时用 `TryResetLoggerFactory` 解除自己的绑定，工厂由创建方释放。

业务代码可提前创建 Microsoft.Extensions.Logging 的 ILogger。应用启动后只需绑定一次日志工厂，已创建的记录器也会使用当前工厂。

## 安装

以下示例使用 .NET 8 SDK 和控制台模板的隐式 using。已有项目可跳过前两条命令。

```bash
dotnet new console -n LoggingDemo -f net8.0
cd LoggingDemo
dotnet add package MasterServer.Lib.Logging --version 2.1.1
dotnet add package Microsoft.Extensions.Logging.Console --version 8.0.0
```

本版依赖 `Microsoft.Extensions.Logging.Abstractions` 10.0.16。最后一条命令为这个独立示例提供控制台输出，已有日志工厂的应用可以省略它。

## 第一次运行

用下面的内容替换 `Program.cs`，执行 `dotnet run`。

```csharp
using MasterServer.Lib.Logging;
using Microsoft.Extensions.Logging;

var log = LogProvider.CreateLogger<Reader>();
log.Info("绑定前的消息");

using var factory = LoggerFactory.Create(builder =>
    builder.SetMinimumLevel(LogLevel.Information).AddConsole());
LogProvider.SetLoggerFactory(factory);
try
{
    log.LogInformation("已启动 {Station}", "A01");
    log.Warn("重试第 {Attempt} 次", 1);
    new Reader().Read();
}
finally
{
    LogProvider.TryResetLoggerFactory(factory);
}

public sealed class Reader
{
    private static readonly ILogger Logger = LogProvider.CreateLogger("Line.Speed");
    public void Read() => Logger.Info("当前速度 {Speed}", 120);
}
```

控制台应出现包含 `已启动 A01`、`重试第 1 次`、`当前速度 120` 的三条消息。绑定前使用空日志工厂，之前的消息不会缓存或补发。

## 在自己的程序中接入

1. **选择类别**。服务类用 `LogProvider.CreateLogger<T>()`，运行时才知道类型时用 `LogProvider.CreateLogger(type)`，按业务分类时用 `LogProvider.CreateLogger("Line.Speed")`。可将结果保存在静态只读字段中。
2. **绑定输出**。已有依赖注入容器时，从最终容器取得 `ILoggerFactory` 并调用 `LogProvider.SetLoggerFactory(factory)`。使用 `MasterServer.Lib.Ioc` 且已注册工厂时，容器初始化会自动绑定。需要默认控制台和日期文件时可安装 `MasterServer.Lib.Logging.NLog` 2.1.1 并调用 `NlogExtensions.InitializeNLog()`。
3. **记录事件**。用 `Microsoft.Extensions.Logging` 的标准方法或本包的 `Trace`、`Debug`、`Info`、`Warn`、`Error`、`Fatal`。`Fatal` 对应 Critical。保留消息模板和参数，捕获异常时写 `log.Error(ex, "读取 {Address} 失败", address)`。
4. **关闭**。先停止使用日志的后台任务。工厂由创建者释放，若由容器管理请随容器释放。示例中的 `TryResetLoggerFactory(factory)` 只在传入工厂仍是当前工厂时解绑，旧宿主退出不会清除后续宿主安装的工厂。

## 常见问题

- **没有输出**。检查是否已绑定实际工厂、工厂是否配置输出目标、类别和级别是否被过滤。`LogProvider.Factory` 可用于检查当前工厂。
- **切换工厂后仍写旧文件**。通过 `LogProvider.CreateLogger` 创建的记录器才会跟随切换。从旧的 `ILoggerFactory` 直接取得的实例仍归原工厂管理。新工厂生效后，旧工厂仍由创建者负责关闭。
- **多个组件各自配置日志**。`LogProvider` 在同一进程中共享绑定。建议应用入口统一管理，组件只创建记录器。

---

维护者 [dengjianhua](https://github.com/22Eric) · [NuGet 2.1.1](https://www.nuget.org/packages/MasterServer.Lib.Logging/2.1.1) · [私下报告安全问题](https://www.nuget.org/packages/MasterServer.Lib.Logging/2.1.1/ContactOwners)
