using Autofac;
using Autofac.Extras.DynamicProxy;
using Castle.DynamicProxy;
using MasterServer.Lib.Ioc;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests.Infrastructure;

[TestClass, DoNotParallelize]
public class DynamicProxyTests
{
    public interface ICounter
    {
        int Increment(int value);
    }

    public class Counter : ICounter
    {
        public virtual int Increment(int value) => checked(value + 1);
        public int Direct(int value) => value + 1;
    }

    public sealed class Probe : IInterceptor, IDisposable
    {
        public int Calls { get; private set; }
        public int Disposals { get; private set; }

        public void Intercept(IInvocation invocation)
        {
            Calls++;
            invocation.Proceed();
        }

        public void Dispose() => Disposals++;
    }

    [TestCleanup]
    public void Cleanup() => ServiceInstaller.Shutdown();

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ProxiesRespectScopesAndPropagateTargetErrors(bool useInterface)
    {
        var builder = ServiceInstaller.ContainerBuilder;
        builder.RegisterType<Probe>().InstancePerLifetimeScope();
        if (useInterface)
            builder.RegisterType<Counter>().As<ICounter>().EnableInterfaceInterceptors()
                .InterceptedBy(typeof(Probe)).InstancePerLifetimeScope();
        else
            builder.RegisterType<Counter>().EnableClassInterceptors()
                .InterceptedBy(typeof(Probe)).InstancePerLifetimeScope();
        ServiceInstaller.RegisterAssemblies(null, typeof(DynamicProxyTests).Assembly);

        ICounter Resolve(ILifetimeScope scope) =>
            useInterface ? scope.Resolve<ICounter>() : scope.Resolve<Counter>();

        Probe probe;
        using (var scope = ServiceInstaller.BeginLifetimeScope())
        {
            probe = scope.Resolve<Probe>();
            var service = Resolve(scope);
            Assert.AreSame(service, Resolve(scope));
            Assert.AreEqual(42, service.Increment(41));
            Assert.ThrowsException<OverflowException>(() => service.Increment(int.MaxValue));
            if (!useInterface) Assert.AreEqual(42, ((Counter)service).Direct(41));
            Assert.AreEqual(2, probe.Calls);

            using var other = ServiceInstaller.BeginLifetimeScope();
            Assert.AreNotSame(service, Resolve(other));
            Assert.AreEqual(2, Resolve(other).Increment(1));
            Assert.AreEqual(1, other.Resolve<Probe>().Calls);
            Assert.AreEqual(2, probe.Calls);
        }
        Assert.AreEqual(1, probe.Disposals);
        ServiceInstaller.Shutdown();
        Assert.AreEqual(1, probe.Disposals);
    }

    [TestMethod]
    public void RestartDoesNotRetainManualProxyRegistrations()
    {
        var builder = ServiceInstaller.ContainerBuilder;
        builder.RegisterType<Probe>();
        builder.RegisterType<Counter>().EnableClassInterceptors().InterceptedBy(typeof(Probe));
        ServiceInstaller.RegisterAssemblies(null, typeof(DynamicProxyTests).Assembly);
        Assert.IsTrue(ProxyUtil.IsProxy(ServiceInstaller.Resolve<Counter>()));
        ServiceInstaller.Shutdown();

        ServiceInstaller.ContainerBuilder.RegisterType<Counter>();
        ServiceInstaller.RegisterAssemblies(null, typeof(DynamicProxyTests).Assembly);
        Assert.AreEqual(typeof(Counter), ServiceInstaller.Resolve<Counter>().GetType());
    }
}
