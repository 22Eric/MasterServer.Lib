# MasterServer.Lib.Logging.NLog

**NLog 控制台和文件日志 · 2.1.1 · .NET Standard 2.0**

**2.1.2 候选版（尚未发布）**　随包提供中文 XML 智能提示，保留原有调用方式。下文安装命令仍使用已发布的 2.1.1。

依赖注入应用用 `AddNlog`，独立应用用 `InitializeNLog`。两种方式都会影响全局 `NLog` 配置，退出时先停止日志写入再关闭。

安装后可直接使用默认的控制台、每日普通日志和错误日志，也可以加载自己的 NLog 配置。下面两种启动方式任选一种。

本版采用 NLog.Extensions.Logging 6.1.4 和 Microsoft.Extensions.DependencyInjection.Abstractions 10.0.16。

## 安装

以下示例使用 .NET 8 SDK 和控制台模板的隐式 using。已有项目可跳过前两条命令。

```bash
dotnet new console -n LoggingNLogDemo -f net8.0
cd LoggingNLogDemo
dotnet add package MasterServer.Lib.Logging.NLog --version 2.1.1
```

包会带入 `MasterServer.Lib.Logging` 和 `NLog.Extensions.Logging`。扩展类位于 `MasterServer.Lib.Logging` 命名空间，类名为 `NlogExtensions`。

## 方式一 · 独立程序

将 `Program.cs` 替换为以下内容，执行 `dotnet run`。程序把绝对日志目录打印到控制台，方便找到输出文件。

```csharp
using MasterServer.Lib.Logging;

var directory = Path.GetFullPath("logs");
Console.WriteLine(directory);
NlogExtensions.InitializeNLog(logDirectory: directory,
    minLevel: NLog.LogLevel.Info, monthsToKeep: 1);
try
{
    var log = LogProvider.CreateLogger("Station.A01");
    log.Info("采集启动，周期 {Interval} ms", 500);
    log.Error(new TimeoutException("模拟超时"), "读取 {Point} 失败", "Speed");
}
finally
{
    NlogExtensions.ShutdownNLog();
}
```

错误来自主动构造的演示异常。程序正常退出后，目录内应有当天的两个文件。普通日志包含启动与超时两条记录，错误日志只包含超时记录。

| 默认配置 | 行为 |
| --- | --- |
| 控制台和 `yyyy-MM-dd.log` | 从 `minLevel` 到 Fatal，省略时从 Debug 开始 |
| `yyyy-MM-dd-error.log` | 独立记录 Error 到 Fatal |
| `logDirectory` | 默认 `logs`，需要确定目录时传绝对路径 |
| `monthsToKeep` | 默认 3，按每月 31 天设置文件目标的 `MaxArchiveDays` |
| 异步输出 | 每个目标的队列上限 5000，队列满时阻塞写入方 |

## 方式二 · 已使用依赖注入

把 `Program.cs` **整体替换** 为下例，执行 `dotnet run`。`AddNlog` 会清除现有日志提供程序，把 Microsoft 的最低级别设为 Trace，最终由 NLog 规则过滤。需要同时保留其他提供程序时注意注册顺序。

```csharp
using MasterServer.Lib.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var services = new ServiceCollection();
services.AddNlog(monthsToKeep: 1);
try
{
    using var provider = services.BuildServiceProvider();
    var factory = provider.GetRequiredService<ILoggerFactory>();
    LogProvider.SetLoggerFactory(factory);
    try
    {
        provider.GetRequiredService<ILogger<Worker>>().LogInformation("服务已启动");
        LogProvider.CreateLogger("Line").Info("采集已启动");
    }
    finally
    {
        LogProvider.TryResetLoggerFactory(factory);
    }
}
finally
{
    NlogExtensions.ShutdownNLog();
}

public sealed class Worker { }
```

- 在已有宿主中复用应用的最终容器。只使用注入的 `ILogger<T>` 时可省略 `LogProvider` 绑定和解绑。
- `AddNlog` 负责注册提供程序。若同时使用 `MasterServer.Lib.Ioc`，将 `services` 交给 `ServiceInstaller.RegisterAssemblies`，它会自动绑定最终容器的工厂。退出时先 `ServiceInstaller.Shutdown()`，再 `NlogExtensions.ShutdownNLog()`。
- `ShutdownNLog()` 会刷新队列并关闭全局 NLog。应在所有日志生产者停止后由应用入口调用一次。

## 使用自己的配置文件

例如将以下内容保存到工作目录的 `NLog.config`，将方式一的初始化替换为 `NlogExtensions.InitializeNLog(configFile: Path.GetFullPath("NLog.config"))`，或在方式二使用 `services.AddNlog(configFile: Path.GetFullPath("NLog.config"))`。

```xml
<nlog xmlns="http://www.nlog-project.org/schemas/NLog.xsd"
      xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
  <targets>
    <target name="stdout" xsi:type="Console"
            layout="${longdate}|${level}|${logger}|${message} ${exception:format=tostring}" />
  </targets>
  <rules>
    <logger name="*" minlevel="Info" writeTo="stdout" />
  </rules>
</nlog>
```

此配置只写控制台。指定 `configFile` 后采用文件中的目标和规则，默认目录、级别与保留天数不再生成。部署时带上配置文件。若启动后看不到文件，先核对实际加载的配置、目录写权限和最低级别，再检查进程退出前是否已刷新。

---

维护者 [dengjianhua](https://github.com/22Eric) · [NuGet 2.1.1](https://www.nuget.org/packages/MasterServer.Lib.Logging.NLog/2.1.1) · [私下报告安全问题](https://www.nuget.org/packages/MasterServer.Lib.Logging.NLog/2.1.1/ContactOwners)
