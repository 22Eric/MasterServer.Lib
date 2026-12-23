using MasterServer.Lib.Ioc;
using MasterServer.Lib.Logging;
using MasterServer.Lib.Plc.Modbus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests.Infrastructure;

[TestClass, DoNotParallelize]
public class LoggingTests
{
    [TestCleanup]
    public void Cleanup()
    {
        ServiceInstaller.Shutdown();
        NlogExtensions.ShutdownNLog();
        LogProvider.SetLoggerFactory(null);
    }

    [TestMethod]
    public void ExistingLoggersFollowFactoryChangesAndShutdown()
    {
        var typed = LogProvider.CreateLogger<LoggingTests>();
        var byType = LogProvider.CreateLogger(typeof(LoggingTests));
        var named = LogProvider.CreateLogger("line.A");
        Assert.IsFalse(typed.IsEnabled(LogLevel.Error));

        var first = new Recorder();
        var second = new Recorder();
        using var original = LoggerFactory.Create(builder => builder.AddProvider(first));
        using var replacement = LoggerFactory.Create(builder => builder.AddProvider(second));
        LogProvider.SetLoggerFactory(original);
        typed.LogError("first");
        LogProvider.SetLoggerFactory(replacement);
        Assert.IsFalse(LogProvider.TryResetLoggerFactory(original));
        byType.LogError("second");
        named.LogError("third");
        Assert.IsTrue(LogProvider.TryResetLoggerFactory(replacement));
        named.LogError("after");
        CollectionAssert.AreEqual(new[] { typeof(LoggingTests).FullName + ":first" }, first.Lines);
        CollectionAssert.AreEqual(new[] { typeof(LoggingTests).FullName + ":second", "line.A:third" }, second.Lines);
    }

    [TestMethod]
    public void FirstFailedReadAfterBindingUsesContainerFactoryAndIncludesContext()
    {
        var connection = new ModbusConnectInfo { Id = "line-2", SlaveId = "1" };
        var config = new ProtocolTests.Config { Connection = new() { connection } };
        using var point = new ModbusItem<short> { Name = "pressure", Addr = "invalid", ParentConfig = config };
        using var array = new ModbusArray<short> { Name = "levels", Addr = "65536",
            DataItems = new() { new DataItem<short>() }, ParentConfig = config };
        var provider = new Recorder();
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddProvider(provider));
        ServiceInstaller.RegisterAssemblies(services);

        Assert.IsFalse(point.TryRead(out _));
        Assert.IsFalse(array.TryRead(out _));
        Assert.AreEqual(2, provider.Lines.Count);
        StringAssert.Contains(provider.Lines[0], "pressure");
        StringAssert.Contains(provider.Lines[0], "invalid");
        StringAssert.Contains(provider.Lines[1], "levels");
        StringAssert.Contains(provider.Lines[1], "65536");
        Assert.IsTrue(provider.Lines.All(line => line.Contains("line-2")));
        Assert.IsTrue(provider.Errors.All(ex => ex is ArgumentOutOfRangeException));
    }

    [TestMethod]
    public void DiShutdownFlushesTheFirstReadErrorToFile()
    {
        var folder = Directory.CreateTempSubdirectory("masterserver-di-log-");
        try
        {
            var path = Path.Combine(folder.FullName, "nlog.config");
            var output = Path.Combine(folder.FullName, "startup.log");
            File.WriteAllText(path, $$"""
                <nlog xmlns="http://www.nlog-project.org/schemas/NLog.xsd"
                      xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
                  <targets async="true">
                    <target xsi:type="File" name="file" fileName="{{System.Security.SecurityElement.Escape(output)}}"
                            layout="${message}|${exception:format=type}"/>
                  </targets>
                  <rules><logger name="*" minlevel="Error" writeTo="file"/></rules>
                </nlog>
                """);
            using var item = new ModbusItem<short> { Name = "line-pressure", Addr = "invalid" };
            var services = new ServiceCollection();
            services.AddNlog(path);
            ServiceInstaller.RegisterAssemblies(services);
            Assert.AreSame(ServiceInstaller.Resolve<ILoggerFactory>(), LogProvider.Factory);
            var connection = new ModbusConnectInfo { Id = "device-17" };
            Assert.AreEqual((short)0, item.Read(connection));
            ServiceInstaller.Shutdown();
            NlogExtensions.ShutdownNLog();
            var line = File.ReadAllText(output);
            StringAssert.Contains(line, "line-pressure");
            StringAssert.Contains(line, "device-17");
            StringAssert.Contains(line, "ArgumentOutOfRangeException");
        }
        finally
        {
            ServiceInstaller.Shutdown();
            NlogExtensions.ShutdownNLog();
            folder.Delete(true);
        }
    }

    [TestMethod]
    public void ImmediateShutdownFlushesAsyncFilesAndAllowsRestart()
    {
        var folder = Directory.CreateTempSubdirectory("masterserver-log-");
        try
        {
            var logger = LogProvider.CreateLogger("startup");
            for (int i = 0; i < 2; i++)
            {
                NlogExtensions.InitializeNLog(logDirectory: folder.FullName);
                logger.LogError("last message {Run}", i);
                NlogExtensions.ShutdownNLog();
                Assert.AreSame(NullLoggerFactory.Instance, LogProvider.Factory);
                var text = string.Join("", folder.GetFiles("*-error.log").Select(f => File.ReadAllText(f.FullName)));
                StringAssert.Contains(text, "last message " + i);
            }
        }
        finally
        {
            NlogExtensions.ShutdownNLog();
            folder.Delete(true);
        }
    }

    private sealed class Recorder : ILoggerProvider
    {
        public List<string> Lines { get; } = new();
        public List<Exception?> Errors { get; } = new();
        public ILogger CreateLogger(string categoryName) => new Sink(this, categoryName);
        public void Dispose() { }

        private sealed class Sink(Recorder owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel level) => true;
            public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                owner.Lines.Add(category + ":" + formatter(state, exception));
                owner.Errors.Add(exception);
            }
        }
    }
}
