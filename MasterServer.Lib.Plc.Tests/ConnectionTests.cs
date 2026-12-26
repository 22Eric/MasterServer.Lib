using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.ModbusRtu;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests;

[TestClass]
public class ConnectionTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    [TestMethod, TestCategory("PlcGroup")]
    public async Task GroupedConnectionServesQueuedOperationsInOrderEvenAfterFailure()
    {
        var connection = Device("fifo");
        connection.AutoGroupPolling = true;
        var session = connection.Session;
        using var release = new ManualResetEventSlim();
        var order = new List<int>();
        // 独立线程使先后次序和断言不受线程池扩容速度影响。
        Task<int> Submit(int id) => Task.Factory.StartNew(() => session.Execute(() =>
        {
            order.Add(id);
            if (id == 1 && !release.Wait(Limit)) throw new TimeoutException();
            if (id == 2) throw new IOException("模拟写入失败");
            return session.Execute(() => id);
        }), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        var first = Submit(1);
        Task<int> write, next;
        try
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => session.PendingOperations == 1, Limit));
            write = Submit(2);
            Assert.IsTrue(SpinWait.SpinUntil(() => session.PendingOperations == 2, Limit));
            next = Submit(3);
            Assert.IsTrue(SpinWait.SpinUntil(() => session.PendingOperations == 3, Limit));
            Assert.AreEqual(42, Device("independent").Session.Execute(() => 42));
        }
        finally { release.Set(); }
        Assert.AreEqual(1, await first.WaitAsync(Limit));
        await Assert.ThrowsExceptionAsync<IOException>(() => write.WaitAsync(Limit));
        Assert.AreEqual(3, await next.WaitAsync(Limit));
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, order);
        Assert.AreEqual(0, session.PendingOperations);
    }

    [TestMethod]
    public void SynchronousConnectionDoesNotCaptureCallingContext()
    {
        var original = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
            ConnectionSession.OpenSynchronously(async () =>
            {
                Assert.IsNull(SynchronizationContext.Current);
                await Task.Yield();
                Assert.IsNull(SynchronizationContext.Current);
            });
        }
        finally { SynchronizationContext.SetSynchronizationContext(original); }
    }

    [TestMethod]
    public async Task TcpLoopbackReadsFromSelectedEndpointAndClosesReplacedSocket()
    {
        using var first = new TcpListener(IPAddress.Loopback, 0);
        using var second = new TcpListener(IPAddress.Loopback, 0);
        first.Start();
        second.Start();
        var info = Device("loopback");
        info.Address = IPAddress.Loopback.ToString();
        info.SlaveId = "1";
        info.Port = ((IPEndPoint)first.LocalEndpoint).Port;
        using var item = new ModbusItem<short> { Addr = "5" };
        try
        {
            var original = ModbusConnector.Instance.Connect(info);
            using var peer = await first.AcceptTcpClientAsync().WaitAsync(Limit);
            Assert.AreSame(original, ModbusConnector.Instance.Connect(info));
            Assert.AreEqual(0, original.Transport.Retries);
            info.Port = ((IPEndPoint)second.LocalEndpoint).Port;
            Assert.IsFalse(info.IsConnected());
            var reading = Task.Run(() => item.Read(info));
            using var other = await second.AcceptTcpClientAsync().WaitAsync(Limit);
            var buffer = new byte[12];
            Assert.AreEqual(0, await peer.GetStream().ReadAsync(buffer.AsMemory()).AsTask().WaitAsync(Limit));
            var stream = other.GetStream();
            await stream.ReadExactlyAsync(buffer).AsTask().WaitAsync(Limit);
            CollectionAssert.AreEqual(new byte[] { 1, 3, 0, 5, 0, 1 }, buffer[6..]);
            await stream.WriteAsync(new byte[] { buffer[0], buffer[1], 0, 0, 0, 5, 1, 3, 2, 0, 42 });
            Assert.AreEqual((short)42, await reading.WaitAsync(Limit));
            info.Disconnect();
            Assert.AreEqual(0, await stream.ReadAsync(buffer.AsMemory()).AsTask().WaitAsync(Limit));
        }
        finally { info.Disconnect(); }
    }

    [TestMethod]
    public void FailedHealthCheckClosesHandleAndReopenUsesFreshClient()
    {
        var info = Device("A");
        int closes = 0;
        bool online = false;
        var manager = new ConnectionManager<ModbusConnectInfo, object>(c => c.Port, _ =>
            new ConnectionHandle<object>(new object(), () => online, () => closes++));
        Assert.ThrowsException<IOException>(() => manager.Connect(info));
        Assert.AreEqual(1, closes);
        Assert.IsFalse(manager.Connected(info));
        online = true;
        info.Disconnect();
        manager.Connect(info);
        Assert.IsTrue(manager.Connected(info));
        manager.DisconnectAll();
        Assert.AreEqual(2, closes);
    }

    [TestMethod]
    public void InvalidTcpEndpointPreservesOriginalFailureDuringRetryDelay()
    {
        var info = Device("bad");
        info.Address = "invalid-ip";
        var connector = ModbusConnector.Instance;
        Assert.ThrowsException<FormatException>(() => connector.Connect(info));
        Assert.IsFalse(info.IsConnected());
        Assert.ThrowsException<FormatException>(() => connector.Connect(info));
        info.Disconnect();
    }

    [TestMethod]
    public void RetryDelayIsLocalAndEndpointChangeReleasesOldHandle()
    {
        int attempts = 0;
        var manager = Manager(info =>
        {
            attempts++;
            if (info.Address == "offline") throw new TimeoutException(info.Id);
            return new DeviceClient();
        });
        var a = Device("A");
        a.Address = "offline";
        var b = Device("B");
        Assert.ThrowsException<TimeoutException>(() => manager.Connect(a));
        var original = manager.Connect(b);
        Assert.ThrowsException<TimeoutException>(() => manager.Connect(a));
        Assert.AreEqual(2, attempts);
        a.Address = "new";
        var recovered = manager.Connect(a);
        b.Port++;
        Assert.IsFalse(manager.Connected(b));
        var replacement = manager.Connect(b);
        Assert.AreNotSame(original, replacement);
        Assert.AreEqual(1, original.Closes);
        Assert.IsTrue(manager.Connected(a));
        manager.DisconnectAll();
        Assert.AreEqual(1, recovered.Closes);
        Assert.AreEqual(1, replacement.Closes);
        Assert.IsFalse(manager.Connected(b));
    }

    [TestMethod]
    public async Task SameIdInDifferentConfigsDoesNotShareSessions()
    {
        var manager = Manager(_ => new DeviceClient());
        var first = Device("A");
        var second = Device("A");
        var config = new ProtocolTests.Config { Connection = new() { first } };
        var a = manager.Connect(first);
        var b = manager.Connect(second);
        Assert.AreNotSame(a, b);
        await config.StopAsync();
        Assert.AreEqual(1, a.Closes);
        Assert.IsTrue(manager.Connected(second));
        second.Disconnect();
        second.Disconnect();
        Assert.AreEqual(1, b.Closes);
    }

    [TestMethod]
    public async Task ConcurrentOpenCreatesOneClientAndDoesNotBlockAnotherDevice()
    {
        var a = Device("A");
        var b = Device("B");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        int opened = 0;
        var manager = Manager(info =>
        {
            if (info == a)
            {
                Interlocked.Increment(ref opened);
                entered.TrySetResult();
                if (!release.Wait(Limit)) throw new TimeoutException();
            }
            return new DeviceClient();
        });
        var first = Task.Run(() => manager.Connect(a));
        await entered.Task.WaitAsync(Limit);
        var others = Enumerable.Range(0, 8).Select(_ => Task.Run(() => manager.Connect(a))).ToArray();
        try
        {
            var independent = await Task.Run(() => manager.Connect(b)).WaitAsync(Limit);
            Assert.AreSame(independent, manager.Connect(b));
        }
        finally { release.Set(); }
        var clients = await Task.WhenAll(others.Append(first)).WaitAsync(Limit);
        Assert.AreEqual(1, opened);
        Assert.IsTrue(clients.All(client => ReferenceEquals(client, clients[0])));
        manager.DisconnectAll();
    }

    [TestMethod]
    public async Task DisconnectWaitsForInFlightTransferThenAllowsReopen()
    {
        var manager = Manager(_ => new DeviceClient());
        var device = Device("A");
        var client = manager.Connect(device);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transfer = Task.Run(() => manager.Execute(device, active =>
        {
            entered.SetResult();
            if (!release.Wait(Limit)) throw new TimeoutException();
            return active.Closes;
        }));
        await entered.Task.WaitAsync(Limit);
        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disconnect = Task.Run(() =>
        {
            closing.SetResult();
            device.Disconnect();
        });
        await closing.Task.WaitAsync(Limit);
        release.Set();
        Assert.AreEqual(0, await transfer.WaitAsync(Limit));
        await disconnect.WaitAsync(Limit);
        Assert.AreEqual(1, client.Closes);
        Assert.AreNotSame(client, manager.Connect(device));
        device.Disconnect();
    }

    [TestMethod]
    public void UncertainWriteIsNeverReplayedAndBrokenClientIsEvicted()
    {
        var manager = Manager(_ => new DeviceClient());
        var device = Device("A");
        var client = manager.Connect(device);
        int submitted = 0;
        void Write() => manager.Execute<bool>(device, _ =>
        {
            submitted++;
            throw new IOException("disconnected after send");
        });
        Assert.ThrowsException<IOException>(Write);
        Assert.AreEqual(1, client.Closes);
        Assert.IsFalse(manager.Connected(device));
        Assert.ThrowsException<IOException>(Write);
        Assert.AreEqual(1, submitted);
        device.ReConnectSeconds = 0;
        var next = manager.Connect(device);
        Assert.AreNotSame(client, next);
        Assert.ThrowsException<FormatException>(() => manager.Execute<bool>(device, _ => throw new FormatException()));
        Assert.AreSame(next, manager.Connect(device));
        device.Disconnect();
    }

    [DataTestMethod]
    [DataRow(null, StopBits.One)]
    [DataRow("One5", StopBits.OnePointFive)]
    [DataRow("OnePointFive", StopBits.OnePointFive)]
    [DataRow("two", StopBits.Two)]
    public void RtuSettingsHandleDefaultsAndLegacyAlias(string? text, StopBits bits)
    {
        var info = SerialDevice();
        info.StopBits = text;
        Assert.AreEqual((Parity.None, bits), ModbusRtuConnector.Settings(info));
    }

    [DataTestMethod]
    [DataRow("None", "Even", "1")]
    [DataRow("wrong", "Even", "1")]
    [DataRow("One", "invalid", "1")]
    [DataRow("One", "Even", "0")]
    [DataRow("One", "Even", "248")]
    public void InvalidSerialSettingsAreRejectedBeforeOpening(string stop, string parity, string slave)
    {
        var device = SerialDevice();
        device.StopBits = stop;
        device.Parity = parity;
        device.SlaveId = slave;
        try
        {
            ModbusRtuConnector.Instance.Connect(device);
            Assert.Fail("Expected validation to reject the connection");
        }
        catch (ArgumentException ex)
        {
            Assert.IsTrue(ex.ParamName is "StopBits" or "Parity" or "SlaveId");
        }
        Assert.IsFalse(device.IsConnected());
    }

    private static ModbusRtuConnectInfo SerialDevice() =>
        new() { PortName = "COM_TEST", BaudRate = 19200, SlaveId = "1" };

    private static ModbusConnectInfo Device(string id) =>
        new() { Id = id, Address = "local", Port = 502, ReConnectSeconds = 60 };

    private sealed class DeviceClient
    {
        public int Closes;
    }

    private static ConnectionManager<ModbusConnectInfo, DeviceClient> Manager(Func<ModbusConnectInfo, DeviceClient> open) =>
        new(info => info.Port, info =>
        {
            var client = open(info);
            return new ConnectionHandle<DeviceClient>(client, () => client.Closes == 0, () => client.Closes++);
        });
}
