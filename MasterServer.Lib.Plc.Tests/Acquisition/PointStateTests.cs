using System.Net;
using System.Net.Sockets;
using MasterServer.Lib.Plc.Mc;
using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.S7Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NModbus;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

[TestClass, DoNotParallelize]
public class PointStateTests
{
    [TestMethod]
    public async Task ModbusTcpGroupedReadbackAndRecovery()
    {
        await using var device = new ModbusFieldDevice();
        using var item = new ModbusItem<short> { Addr = ModbusFieldDevice.Command.ToString() };
        await Exercise(item, device.Connection, false, down => device.Offline = down);
        Assert.AreEqual(1, device.Writes[0]);
    }

    [TestMethod]
    public async Task ModbusRtuReadbackAndRecovery()
    {
        using var wire = new SubscriptionScaleTests.RtuStream();
        using var master = new ModbusFactory().CreateRtuMaster(wire);
        master.Transport.Retries = 0;
        var connection = new SubscriptionScaleTests.MemoryRtu { SlaveId = "1", Master = master };
        using var item = new ModbusItem<short> { Addr = "0" };
        await Exercise(item, connection, false, down => wire.Offline = down);
    }

    [TestMethod]
    public void RtuReadbackRequiresSameSerialPort()
    {
        using var wire = new SubscriptionScaleTests.RtuStream();
        using var master = new ModbusFactory().CreateRtuMaster(wire);
        var connection = new SubscriptionScaleTests.MemoryRtu { SlaveId = "1", PortName = "A", Master = master };
        using var item = new ModbusItem<short> { Addr = "0" };
        Assert.IsTrue(item.Write(connection, 42));
        connection.PortName = "B";
        Assert.IsTrue(item.TryRead(connection, out _));
        Assert.AreEqual(PlcWriteReadback.Pending, item.GetState().WriteReadback);
        connection.PortName = "A";
        Assert.IsTrue(item.TryRead(connection, out _));
        Assert.AreEqual(PlcWriteReadback.Matched, item.GetState().WriteReadback);
    }

    [TestMethod]
    public async Task S7ArrayWriteUpdatesCacheBeforeReadback()
    {
        await using var device = new S7Loopback([]);
        using var node = new S7Array<short> { Addr = S7Loopback.Command.ToString(), DataItems = [new()] };
        node.InitializeDataItems();
        short[] input = [17];
        device.BeforeReply = () =>
        {
            input[0] = 11;
            return Task.CompletedTask;
        };
        Assert.IsTrue(node.Write(device.Connection, input));
        device.BeforeReply = null;
        Assert.AreEqual((short)11, input[0]);
        var written = node.GetStates().Single();
        Assert.AreEqual((short)17, written.LastWriteValue);
        Assert.AreEqual(PlcDataSource.Write, written.Source);
        Assert.AreEqual((short)17, written.Data);
        Assert.IsNull(written.LastReadAt);
        Assert.IsTrue(node.ReadResult(device.Connection).IsSuccess);
        Assert.AreEqual(PlcWriteReadback.Matched, node.GetStates().Single().WriteReadback);
    }

    [TestMethod]
    public async Task S7ReadbackAndRecovery()
    {
        await using var device = new S7Loopback([]);
        using var item = new S7Item<short> { Addr = S7Loopback.Command.ToString() };
        await Exercise(item, device.Connection, true, down => device.BadAddress = down ? S7Loopback.Command : -1);
        Assert.AreEqual(1, device.Writes);
    }

    [TestMethod]
    public async Task McGroupedReadbackAndRecovery()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        var connection = new McConnectInfo
        {
            Address = IPAddress.Loopback.ToString(), Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            AutoGroupPolling = true, TimeOut = 1500
        };
        using var item = new McItem<short> { Addr = "D0" };
        Task Read(NetworkStream stream) => McCompatibilityTests.Exchange(stream, token, 0x50,
            [1, 4, 0, 0, 0, 0, 0, 0xa8, 1, 0], [42, 0]);
        async Task Serve()
        {
            using (var client = await listener.AcceptTcpClientAsync(token))
            {
                var stream = client.GetStream();
                await McCompatibilityTests.Exchange(stream, token, 0x50,
                    [1, 0x14, 0, 0, 0, 0, 0, 0xa8, 1, 0, 42, 0], []);
                await Read(stream);
                await stream.ReadExactlyAsync(new byte[21], token); // 第二轮收完请求后断开。
            }
            using var recovered = await listener.AcceptTcpClientAsync(token);
            await Read(recovered.GetStream());
            await Read(recovered.GetStream());
        }
        try { await Task.WhenAll(Serve(), Exercise(item, connection, true, _ => { })); }
        finally { connection.Disconnect(); }
    }

    private static async Task Exercise(DataItem<short> item, ConnectInfo connection, bool cachesWrite, Action<bool> fail)
    {
        connection.ReConnectSeconds = 0;
        item.ParentConfig = new ProtocolTests.Config { Connection = [connection] };
        Assert.IsTrue(item.Write(42));
        var written = item.GetState();
        Assert.AreEqual(cachesWrite ? PlcDataSource.Write : PlcDataSource.None, written.Source);
        Assert.AreEqual(PlcWriteReadback.Pending, written.WriteReadback);
        Assert.IsNull(written.LastReadAt);
        var quality = new List<bool>();
        var changes = new List<short>();
        var samples = new List<PollingSample<short>>();
        var prior = new List<PlcPointState<short>>();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var status = item.PollingQualityChanged.Subscribe(quality.Add);
        using var changed = item.DataChanged.Subscribe(changes.Add);
        using var sampled = item.Samples.Subscribe(s =>
        {
            prior.Add(item.GetState());
            samples.Add(s);
            fail(samples.Count == 1);
            // 第四轮只用作屏障，确保第三轮同值恢复已提交。
            if (samples.Count != 4) return;
            item.StopPolling();
            done.TrySetResult();
        });
        item.StartPolling(TimeSpan.FromMilliseconds(5));
        try { await done.Task.WaitAsync(TimeSpan.FromSeconds(8)); }
        finally { await item.StopPollingAsync(); }
        CollectionAssert.AreEqual(new[] { true, false, true }, quality);
        CollectionAssert.AreEqual(new short[] { 42 }, changes);
        Assert.AreEqual(PlcWriteReadback.Matched, prior[1].WriteReadback);
        Assert.AreEqual(samples[0].ReadCompletedAt, prior[2].ReadbackAt);
        Assert.AreEqual(samples[0].ReadCompletedAt, prior[2].LastReadAt);
        Assert.AreEqual(false, prior[2].LastPollSucceeded);
        Assert.AreEqual(samples[1].ReadCompletedAt, prior[2].LastPollAt);
        Assert.AreEqual(true, prior[3].LastPollSucceeded);
        Assert.AreEqual(samples[2].ReadCompletedAt, item.GetState().LastReadAt);
        Assert.AreEqual(PlcDataSource.Read, item.GetState().Source);
        Assert.AreEqual(PlcFreshness.Expired, prior[2].GetFreshness(TimeSpan.FromMinutes(1),
            samples[0].ReadCompletedAt.AddHours(1)));
    }
}
