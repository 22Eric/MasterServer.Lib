# MasterServer.Lib.Ioc

**Autofac 服务注册与作用域 · 2.1.1 · .NET Standard 2.0**

**2.1.2 候选版（尚未发布）**　随包提供中文 XML 智能提示，保留原有调用方式。下文安装命令仍使用已发布的 2.1.1。

启动时用 `RegisterAssemblies` 扫描已有程序集。处理独立任务时用 `BeginLifetimeScope` 创建作用域，任务结束后释放。`Scoped` 在同一作用域内共享实例。

用特性扫描业务程序集，把 Microsoft 依赖注入集合和 Autofac 注册合并到同一个容器。适用于需要按请求、窗口或设备任务管理对象生命周期的应用。

本版使用 Autofac.Extensions.DependencyInjection 11.0.3、Autofac.Extras.DynamicProxy 8.1.1 和 Microsoft.Extensions.DependencyInjection 10.0.16。若宿主锁定了依赖，请核对 Autofac 9.3.5、Castle.Core 5.2.1 的最低版本要求。原有注册和解析方法不变。

## 安装

以下示例使用 .NET 8 SDK 和控制台模板的隐式 using。已有项目可跳过前两条命令。

```bash
dotnet new console -n IocDemo -f net8.0
cd IocDemo
dotnet add package MasterServer.Lib.Ioc --version 2.1.1
```

## 第一次运行

用下面的内容替换 `Program.cs`，执行 `dotnet run`。NuGet 会还原 Autofac 集成、Microsoft.Extensions.DependencyInjection 和 MasterServer.Lib.Logging。

```csharp
using Autofac;
using MasterServer.Lib.Ioc;
using MasterServer.Lib.Ioc.Attributes;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddSingleton(new Station("A01"));
ServiceInstaller.RegisterAssemblies(services, typeof(Reader).Assembly);
try
{
    using var scope = ServiceInstaller.BeginLifetimeScope();
    var reader = scope.Resolve<IReader>();
    Console.WriteLine(reader.Read());
    Console.WriteLine(ReferenceEquals(reader, scope.Resolve<IReader>()));
    foreach (var step in ServiceInstaller.ResolveList<IStep>(scope))
        Console.WriteLine(step.GetType().Name);
}
finally
{
    ServiceInstaller.Shutdown();
}

public record Station(string Code);
public interface IReader { string Read(); }

[Service, Scoped(ProtoTypes.Scoped)]
public sealed class Reader : IReader
{
    private readonly Station station;
    public Reader(Station station) => this.station = station;
    public string Read() => station.Code;
}

public interface IStep { }

[Service, Order(10)]
public sealed class Save : IStep { }

[Service, Order(-10)]
public sealed class Validate : IStep { }
```

预期依次输出 `A01`、`True`、`Validate`、`Save`。第一行来自注入的单例配置，第二行表示同一个作用域内两次解析得到同一实例。最后两行由 `Order` 决定。

## 怎样注册自己的服务

| 用法 | 注册结果 |
| --- | --- |
| `[Service]` 或 `[Repository]` | 可以按类自身及其实现的接口解析 |
| 仅 `[Page]` | 按类自身解析，例如 `scope.Resolve<MainPage>()` |
| `[Scoped(ProtoTypes.Singleton)]` | 整个容器共享一个实例 |
| `[Scoped(ProtoTypes.Scoped)]` | 每个生命周期作用域一个实例 |
| `[Scoped(ProtoTypes.Transient)]` 或未标注生命周期 | 每次请求创建实例 |
| `[Order(n)]` | `ResolveList<T>(scope)` 按整数升序排列，默认 0 |

- 把注册特性直接标在具体实现类上。只有生命周期或排序特性不会触发注册。抽象类和开放泛型会被跳过。提供可用的公开构造函数，扫描注册也启用了 Autofac 属性注入。
- 一次传入所有业务程序集，例如 `ServiceInstaller.RegisterAssemblies(services, typeof(Reader).Assembly, typeof(OtherService).Assembly)`。没有服务集合时第一个参数可以传 `null`。
- 按名称加载可用 `ServiceInstaller.RegisterToIocFromAssembly("MyApp.Services", "plugins/Handlers.dll")`，也可把 `services` 放在第一个参数。相对路径以 `AppContext.BaseDirectory` 为基准，部署时带上对应程序集和依赖。
- 手工 Autofac 注册要在初始化前通过 `ServiceInstaller.ContainerBuilder` 完成。初始化会消费该构建器，重新初始化时也要重新添加手工注册。

## 可选的动态代理

默认扫描不会自动开启拦截。要为接口添加拦截器，请在初始化前手工注册。以下是独立的 `Program.cs`，运行时依次输出 `Increment` 和 `42`。

```csharp
using Autofac;
using Autofac.Extras.DynamicProxy;
using Castle.DynamicProxy;
using MasterServer.Lib.Ioc;

var builder = ServiceInstaller.ContainerBuilder;
builder.RegisterType<TraceCall>().InstancePerLifetimeScope();
builder.RegisterType<Counter>().As<ICounter>().EnableInterfaceInterceptors()
    .InterceptedBy(typeof(TraceCall)).InstancePerLifetimeScope();
ServiceInstaller.RegisterAssemblies(null, typeof(Counter).Assembly);
try
{
    using var scope = ServiceInstaller.BeginLifetimeScope();
    Console.WriteLine(scope.Resolve<ICounter>().Increment(41));
}
finally { ServiceInstaller.Shutdown(); }

public interface ICounter { int Increment(int value); }
public sealed class Counter : ICounter
{
    public int Increment(int value) => value + 1;
}
public sealed class TraceCall : IInterceptor
{
    public void Intercept(IInvocation call)
    {
        Console.WriteLine(call.Method.Name);
        call.Proceed();
    }
}
```

类代理使用 `EnableClassInterceptors()` 并按类解析。被代理的类须可继承，拦截的方法须可重写。手工注册的代理服务不要再标注扫描特性，以免重复注册。重启容器后需重新注册服务和拦截器。

## 作用域、日志与关闭

每个独立任务创建一个 `BeginLifetimeScope()`，在作用域释放前完成异步工作。通过 `scope.Resolve<T>()` 取服务需引用 `Autofac` 命名空间。避免让单例长期持有作用域对象。

`ServiceInstaller.Resolve<T>()` 和无参数的 `ResolveList<T>()` 从根容器获取实例。未初始化时前者返回默认值，后者返回空集合。此时调用 `BeginLifetimeScope()` 会抛出异常。容器建立后若找不到服务，先核对扫描程序集、特性和构造依赖。

`ServiceInstaller` 在进程内维护一个根容器。初始化时若能解析 `ILoggerFactory`，会自动绑定到 `LogProvider`。退出前先结束业务和子作用域，再调用 `Shutdown()` 释放根容器并解除它安装的日志工厂。重复初始化前也要先完成关闭。使用 NLog 时最后再调用 `NlogExtensions.ShutdownNLog()` 刷新日志。

---

维护者 [dengjianhua](https://github.com/22Eric) · [NuGet 2.1.1](https://www.nuget.org/packages/MasterServer.Lib.Ioc/2.1.1) · [私下报告安全问题](https://www.nuget.org/packages/MasterServer.Lib.Ioc/2.1.1/ContactOwners)
