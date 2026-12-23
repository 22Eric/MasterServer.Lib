using System.Reflection;
using Autofac;
using MasterServer.Lib.Ioc;
using MasterServer.Lib.Ioc.Attributes;
using MasterServer.Lib.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests.Infrastructure;

[TestClass, DoNotParallelize]
public class ContainerTests
{
    private static readonly Assembly Assembly = typeof(ContainerTests).Assembly;

    [TestCleanup]
    public void Cleanup()
    {
        ServiceInstaller.Shutdown();
        LogProvider.SetLoggerFactory(null);
    }

    [TestMethod]
    public void LifetimesApplyToConcreteClassesAndInterfaces()
    {
        ServiceInstaller.RegisterAssemblies(null, Assembly);
        using var a = ServiceInstaller.BeginLifetimeScope();
        using var b = ServiceInstaller.BeginLifetimeScope();

        Assert.AreSame(a.Resolve<Singleton>(), b.Resolve<Singleton>());
        Assert.AreSame(a.Resolve<IStore>(), b.Resolve<IStore>());
        Assert.AreSame(a.Resolve<IStore>(), a.Resolve<Store>());
        Assert.AreSame(a.Resolve<ScopedOnly>(), a.Resolve<ScopedOnly>());
        Assert.AreNotSame(a.Resolve<ScopedOnly>(), b.Resolve<ScopedOnly>());
        Assert.AreSame(a.Resolve<ISession>(), a.Resolve<ISession>());
        Assert.AreNotSame(a.Resolve<ISession>(), b.Resolve<ISession>());
        Assert.AreNotSame(a.Resolve<Transient>(), a.Resolve<Transient>());
        Assert.AreNotSame(a.Resolve<IRequest>(), a.Resolve<IRequest>());
        Assert.AreSame(a.Resolve<Screen>(), a.Resolve<Screen>());
        Assert.AreNotSame(a.Resolve<Screen>(), b.Resolve<Screen>());
    }

    [TestMethod]
    public void OrderedServicesIncludeMsDiAndDoNotDuplicateAssembly()
    {
        var services = new ServiceCollection();
        services.AddTransient<IStage, Middle>();
        ServiceInstaller.RegisterAssemblies(services, Assembly, Assembly);
        using var scope = ServiceInstaller.BeginLifetimeScope();
        var stages = ServiceInstaller.ResolveList<IStage>(scope).ToArray();
        CollectionAssert.AreEqual(new[] { typeof(First), typeof(Middle), typeof(Last) },
            stages.Select(s => s.GetType()).ToArray());
        Assert.AreSame(scope.Resolve<First>(), stages[0]);
        Assert.AreEqual(3, ServiceInstaller.ResolveList<IStage>().Count());
    }

    [TestMethod]
    public void AssemblyNameAndFilePathAllowCleanRestart()
    {
        ServiceInstaller.RegisterToIocFromAssembly(Assembly.GetName().Name!);
        var instance = ServiceInstaller.Resolve<Singleton>();
        Assert.ThrowsException<InvalidOperationException>(() => ServiceInstaller.RegisterAssemblies(null, Assembly));
        Assert.AreSame(instance, ServiceInstaller.Resolve<Singleton>());
        ServiceInstaller.Shutdown();
        ServiceInstaller.Shutdown();
        Assert.IsNull(ServiceInstaller.Resolve<Singleton>());
        Assert.IsFalse(ServiceInstaller.ResolveList<IStore>().Any());
        Assert.ThrowsException<InvalidOperationException>(() => ServiceInstaller.BeginLifetimeScope());
        ServiceInstaller.RegisterToIocFromAssembly(Assembly.Location);
        Assert.AreNotSame(instance, ServiceInstaller.Resolve<Singleton>());
    }

    [TestMethod]
    public void OnlyFinalContainerOwnsFactoryAndServicesAreDisposedOnce()
    {
        int created = 0;
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(_ => { created++; return new ProbeFactory(); });
        ServiceInstaller.RegisterAssemblies(services, Assembly);
        var factory = (ProbeFactory)ServiceInstaller.Resolve<ILoggerFactory>();
        Assert.AreSame(factory, LogProvider.Factory);
        Assert.AreEqual(1, created);
        Session session;
        using (var scope = ServiceInstaller.BeginLifetimeScope())
        {
            session = (Session)scope.Resolve<ISession>();
            Assert.AreEqual(0, session.Disposals);
        }
        Assert.AreEqual(1, session.Disposals);
        Assert.AreEqual(0, factory.Disposals);
        ServiceInstaller.Shutdown();
        Assert.AreEqual(1, factory.Disposals);
        Assert.AreSame(NullLoggerFactory.Instance, LogProvider.Factory);
    }

    [TestMethod]
    public void FailedInitializationCanBeRetriedAndDoesNotDetachNewOwner()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(_ => throw new InvalidOperationException("startup failed"));
        Assert.ThrowsException<Autofac.Core.DependencyResolutionException>(() =>
            ServiceInstaller.RegisterAssemblies(services, Assembly));
        Assert.IsNull(ServiceInstaller.ServiceContainer);
        var registered = new ProbeFactory();
        ServiceInstaller.ContainerBuilder.RegisterInstance(registered).As<ILoggerFactory>();
        ServiceInstaller.RegisterAssemblies(null, Assembly);
        Assert.AreSame(registered, LogProvider.Factory);
        using var replacement = new ProbeFactory();
        LogProvider.SetLoggerFactory(replacement);
        ServiceInstaller.Shutdown();
        Assert.AreSame(replacement, LogProvider.Factory);
        Assert.AreEqual(0, replacement.Disposals);
    }

    [Service, Scoped(ProtoTypes.Singleton)] public sealed class Singleton { }
    [Service, Scoped(ProtoTypes.Scoped)] public sealed class ScopedOnly { }
    [Repository, Scoped(ProtoTypes.Transient)] public sealed class Transient { }
    [Page, Scoped(ProtoTypes.Scoped)] public sealed class Screen { }
    public interface IStore { }
    [Repository, Scoped(ProtoTypes.Singleton)] public sealed class Store : IStore { }
    public interface IRequest { }
    [Service, Scoped(ProtoTypes.Transient)] public sealed class Request : IRequest { }
    public interface ISession { }
    [Service, Scoped(ProtoTypes.Scoped)]
    public sealed class Session : ISession, IDisposable
    {
        public int Disposals { get; private set; }
        public void Dispose() => Disposals++;
    }

    public interface IStage { }
    [Service, Order(-10), Scoped(ProtoTypes.Scoped)] public sealed class First : IStage { }
    public sealed class Middle : IStage { }
    [Service, Order(20)] public sealed class Last : IStage { }

    private sealed class ProbeFactory : ILoggerFactory
    {
        public int Disposals { get; private set; }
        public void Dispose() => Disposals++;
        public ILogger CreateLogger(string categoryName) => NullLogger.Instance;
        public void AddProvider(ILoggerProvider provider) { }
    }
}
