using System.Reflection;
using System.Xml.Serialization;
using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.Modbus.Api;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NModbus;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

[TestClass, TestCategory("PlcGroup")]
public class ModbusGroupTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Slow = TimeSpan.FromMinutes(1);
    private readonly Device device = new() { SlaveId = "1", AutoGroupPolling = true };
    private ModbusTests.RecordingMaster Master => (ModbusTests.RecordingMaster)device.Master;

    [UseModbusConnector(typeof(Connector))]
    private sealed class Device : ModbusConnectInfo
    {
        internal IModbusMaster Master { get; } = DispatchProxy.Create<IModbusMaster, ModbusTests.RecordingMaster>();
        public override bool IsConnected() => true;
    }

    private sealed class Connector : IModbusConnector
    {
        public static Connector Instance { get; } = new();
        public bool Connected(BaseModbusConnectInfo conn) => true;
        public IModbusMaster Connect(BaseModbusConnectInfo conn) => ((Device)conn).Master;
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [TestMethod]
    public async Task RegisterWidthByteOrderCoilsAndIntervalsDefineSeparateSegments()
    {
        device.Endian = ModbusEndian.BigEndian;
        var line = new ProtocolTests.Config { Connection = [device] };
        using var a = new ModbusItem<int> { Addr = "65530", ParentConfig = line };
        using var b = new ModbusItem<int> { Addr = "65532", ParentConfig = line };
        using var c = new ModbusItem<int> { Addr = "65534", ParentConfig = line };
        using var coil = new ModbusItem<bool> { Addr = "65534", ParentConfig = line, Data = true };
        using var next = new ModbusItem<bool> { Addr = "65535", ParentConfig = line };
        Master.ReadResponse = () => Master.Requests.Last().Address == 65530 ? [1, 2, 3, 4] : [5, 6];
        Master.CoilResponse = count => [false, true];
        var done = Signal();
        int remaining = 5;
        void Arrive(bool good)
        {
            if (!good) done.TrySetException(new InvalidDataException());
            if (Interlocked.Decrement(ref remaining) == 0) done.TrySetResult();
        }
        using var first = a.DataChanged.Subscribe(_ => Arrive(true));
        using var second = b.DataChanged.Subscribe(_ => Arrive(true));
        using var third = c.DataChanged.Subscribe(_ => Arrive(true));
        using var fourth = coil.Samples.Subscribe(s => Arrive(s.IsGood));
        using var fifth = next.DataChanged.Subscribe(_ => Arrive(true));
        lock (device.Groups)
        {
            a.StartPolling(Slow);
            next.StartPolling(Slow);
            c.StartPolling(Slow + TimeSpan.FromMilliseconds(1));
            b.StartPolling(Slow);
            coil.StartPolling(Slow);
        }
        await done.Task.WaitAsync(Timeout);
        await Task.WhenAll(a.StopPollingAsync(), b.StopPollingAsync(), c.StopPollingAsync(),
            coil.StopPollingAsync(), next.StopPollingAsync()).WaitAsync(Timeout);
        CollectionAssert.AreEquivalent(new[] { (65530, 4), (65534, 2), (65534, 2) }, Master.Requests);
        Assert.AreEqual(0x10002, a.Data);
        Assert.AreEqual(0x30004, b.Data);
        Assert.AreEqual(0x50006, c.Data);
        Assert.IsFalse(coil.Data);
        Assert.IsTrue(next.Data);
    }

    [TestMethod]
    public async Task CustomReadAndBadAddressKeepTheirIndependentPaths()
    {
        var line = new ProtocolTests.Config { Connection = [device] };
        using var custom = new ConfigLoadingTests.LocalModbus { Addr = "5", ParentConfig = line, Data = 9 };
        using var invalid = new ModbusItem<int> { Addr = "65535", ParentConfig = line, Data = 13 };
        var ready = Signal();
        var failed = Signal();
        using var first = custom.Samples.Subscribe(s =>
        {
            custom.StopPolling();
            if (s.IsGood && s.Value == 0) ready.TrySetResult();
        });
        using var second = invalid.Samples.Subscribe(s =>
        {
            if (s.Error is ArgumentOutOfRangeException) failed.TrySetResult();
        });
        custom.StartPolling(Slow);
        invalid.StartPolling(Slow);
        await Task.WhenAll(ready.Task, failed.Task).WaitAsync(Timeout);
        await Task.WhenAll(custom.StopPollingAsync(), invalid.StopPollingAsync()).WaitAsync(Timeout);
        Assert.AreEqual((short)9, custom.Data);
        Assert.AreEqual(13, invalid.Data);
        Assert.AreEqual(0, Master.Requests.Count);
    }

    [TestMethod]
    public void GroupingRequiresExplicitOptInAndRoundTripsThroughXml()
    {
        var serializer = new XmlSerializer(typeof(ModbusConnectInfo));
        using var legacy = new StringWriter();
        serializer.Serialize(legacy, new ModbusConnectInfo());
        Assert.IsFalse(legacy.ToString().Contains("AutoGroupPolling"));
        Assert.IsFalse(legacy.ToString().Contains("MaxPollingGroupLength"));
        using var input = new StringReader(legacy.ToString());
        Assert.IsFalse(((ModbusConnectInfo)serializer.Deserialize(input)!).AutoGroupPolling);
        using var enabled = new StringWriter();
        serializer.Serialize(enabled, new ModbusConnectInfo { AutoGroupPolling = true, MaxPollingGroupLength = 32 });
        using var reader = new StringReader(enabled.ToString());
        var restored = (ModbusConnectInfo)serializer.Deserialize(reader)!;
        Assert.IsTrue(restored.AutoGroupPolling);
        Assert.AreEqual((ushort)32, restored.MaxPollingGroupLength);
    }

    [TestMethod]
    public void ConnectionLimitsUseWireUnitsAndOnlyReduceAutomaticGrouping()
    {
        device.MaxPollingGroupLength = 5;
        var line = new ProtocolTests.Config { Connection = [device] };
        using var coil = new ModbusItem<bool> { Addr = "0", ParentConfig = line };
        using var real = new ModbusItem<float> { Addr = "0", ParentConfig = line };
        using var array = new ModbusArray<int>
        {
            Addr = "10", ParentConfig = line, DataItems = [new(), new(), new()]
        };
        array.InitializeDataItems();
        Assert.AreEqual(5, coil.CreatePollRange().Limit);
        Assert.AreEqual(2, real.CreatePollRange().Limit);
        Assert.IsNull(array.CreatePollRange());
        var other = new Device { SlaveId = "1", AutoGroupPolling = true, MaxPollingGroupLength = ushort.MaxValue };
        line.Connection = [other];
        Assert.AreEqual(2000, coil.CreatePollRange().Limit);
        Assert.AreEqual(50, real.CreatePollRange().Limit);
        other.AutoGroupPolling = false;
        Assert.IsNull(real.CreatePollRange());
    }

    [TestMethod]
    public async Task MixedScalarAndArrayKeepSampleOrderAndAllowManualReadAndWriteInCallback()
    {
        using var point = new ModbusItem<short> { Addr = "20" };
        using var array = new ModbusArray<short> { Addr = "21", DataItems = [new(), new()] };
        var line = new ProtocolTests.Config { Connection = [device], TestShort = point, TestShortArray = array };
        line.InitializeArrayNodes();
        Master.ReadResponse = () => Master.Requests.Count == 1 ? [11, 12, 13] : [72, 73];
        var done = Signal();
        var log = new List<string>();
        using var quality = point.PollingQualityChanged.Subscribe(good => log.Add($"q{good}"));
        using var first = point.Samples.Subscribe(sample => log.Add($"s{sample.Value}"));
        using var change = point.DataChanged.Subscribe(value =>
        {
            log.Add($"d{value}");
            log.Add($"w{point.Write(90)}");
            log.Add($"read{array.Read()[0]}");
        });
        using var snapshot = array.Samples.Subscribe(sample => sample.Value[0] = 99);
        using var last = array.DataChanged.Subscribe(change =>
        {
            log.Add($"a{change.NewArray[0]}/{change.NewArray[1]}");
            done.TrySetResult();
        });
        // 固定首次计划的边界，不依赖两次 StartPolling 之间的调度时机。
        lock (device.Groups)
        {
            array.StartPolling(Slow);
            point.StartPolling(Slow);
        }
        await done.Task.WaitAsync(Timeout);
        await line.StopAsync().WaitAsync(Timeout);
        CollectionAssert.AreEqual(new[] { "qTrue", "s11", "d11", "wTrue", "read72", "a12/13" }, log);
        CollectionAssert.AreEqual(new[] { (20, 3), (20, 1), (21, 2) }, Master.Requests);
        Assert.AreEqual((short)72, array.DataItems[0].Data);
        Assert.AreEqual((short)73, array.DataItems[1].Data);
        Assert.AreEqual((short)72, array.GetStates()[0].LastReadValue);
        Assert.AreEqual(point.GetState().LastPollAt, array.GetStates()[1].LastPollAt);
        Assert.AreEqual(PlcWriteReadback.Pending, point.GetState().WriteReadback);
        Assert.AreEqual((short)11, point.Data);
        Assert.AreEqual(0, device.Groups.Count);
    }

    [TestMethod]
    public async Task FailureIsLimitedToTheReadSegmentAndRecoveryMayHaveTheSameValue()
    {
        var line = new ProtocolTests.Config { Connection = [device] };
        using var a = new ModbusItem<short> { Addr = "0", ParentConfig = line };
        using var b = new ModbusItem<short> { Addr = "1", ParentConfig = line };
        using var c = new ModbusItem<short> { Addr = "3", ParentConfig = line };
        int round = 0;
        Master.ReadResponse = () => Master.Requests.Last().Address == 3 ? [9] : ++round switch
        {
            2 => throw new TimeoutException(),
            3 => [42], // 短响应也不能发布部分结果。
            5 => [0, 0],
            _ => [42, 43]
        };
        var done = Signal();
        var changes = new List<short>();
        var preserved = new List<short>();
        var errors = new List<Type>();
        var quality = new List<bool>();
        var other = new List<bool>();
        using var values = a.DataChanged.Subscribe(changes.Add);
        using var samples = a.Samples.Subscribe(s => { if (!s.IsGood) preserved.Add(a.Data); });
        using var status = b.PollingQualityChanged.Subscribe(quality.Add);
        using var failures = b.Samples.Subscribe(s => { if (!s.IsGood) errors.Add(s.Error.GetType()); });
        using var tail = c.Samples.Subscribe(s =>
        {
            other.Add(s.IsGood);
            if (other.Count != 5) return;
            a.StopPolling();
            b.StopPolling();
            c.StopPolling();
            done.TrySetResult();
        });
        lock (device.Groups)
            foreach (var node in new[] { c, a, b }) node.StartPolling(TimeSpan.FromMilliseconds(1));
        await done.Task.WaitAsync(Timeout);
        await Task.WhenAll(a.StopPollingAsync(), b.StopPollingAsync(), c.StopPollingAsync()).WaitAsync(Timeout);
        CollectionAssert.AreEqual(new short[] { 42, 0 }, changes);
        CollectionAssert.AreEqual(new short[] { 42, 42 }, preserved);
        CollectionAssert.AreEqual(new[] { typeof(TimeoutException), typeof(InvalidDataException) }, errors);
        CollectionAssert.AreEqual(new[] { true, false, true }, quality);
        Assert.IsTrue(other.All(good => good));
        CollectionAssert.AreEqual(Enumerable.Repeat(new[] { (0, 2), (3, 1) }, 5).SelectMany(x => x).ToArray(), Master.Requests);
    }

    [TestMethod]
    public async Task AddingAndRemovingTheMiddlePointRebuildsOnlyTheNextRound()
    {
        var line = new ProtocolTests.Config { Connection = [device] };
        using var a = new ModbusItem<short> { Addr = "10", ParentConfig = line };
        using var b = new ModbusItem<short> { Addr = "11", ParentConfig = line };
        using var c = new ModbusItem<short> { Addr = "12", ParentConfig = line };
        Master.ReadResponse = () =>
        {
            var (address, count) = Master.Requests.Last();
            return Enumerable.Range(address, count).Select(i => (ushort)i).ToArray();
        };
        var interval = TimeSpan.FromMilliseconds(5);
        var done = Signal();
        var middle = new List<short>();
        int rounds = 0;
        using var added = b.Samples.Subscribe(s => middle.Add(s.Value));
        using var tail = c.Samples.Subscribe(_ =>
        {
            switch (++rounds)
            {
                case 1: b.StartPolling(interval); break;
                case 2: b.StopPolling(); break;
                case 3:
                    a.StopPolling();
                    c.StopPolling();
                    done.TrySetResult();
                    break;
            }
        });
        lock (device.Groups)
        {
            a.StartPolling(interval);
            c.StartPolling(interval);
        }
        await done.Task.WaitAsync(Timeout);
        await Task.WhenAll(a.StopPollingAsync(), b.StopPollingAsync(), c.StopPollingAsync()).WaitAsync(Timeout);
        CollectionAssert.AreEqual(new[] { (10, 1), (12, 1), (10, 3), (10, 1), (12, 1) }, Master.Requests);
        CollectionAssert.AreEqual(new short[] { 11 }, middle);
        Assert.AreEqual(0, device.Groups.Count);
    }

    [TestMethod]
    public async Task SlowCallbackDoesNotHoldTheSessionOrPreventStoppingAnotherMember()
    {
        var line = new ProtocolTests.Config { Connection = [device] };
        using var a = new ModbusItem<short> { Addr = "7", ParentConfig = line };
        using var b = new ModbusItem<short> { Addr = "8", ParentConfig = line, Data = 91 };
        using var c = new ModbusItem<short> { Addr = "9", ParentConfig = line };
        Master.ReadResponse = () => [11, 12, 13];
        var entered = Signal();
        var done = Signal();
        using var release = new ManualResetEventSlim();
        using var first = a.DataChanged.Subscribe(_ =>
        {
            entered.TrySetResult();
            if (!release.Wait(Timeout)) done.TrySetException(new TimeoutException());
            throw new InvalidOperationException("模拟业务回调失败。");
        });
        using var second = b.Samples.Subscribe(_ => done.TrySetException(new InvalidOperationException()));
        using var last = c.DataChanged.Subscribe(_ => done.TrySetResult());
        lock (device.Groups)
            foreach (var node in new[] { a, b, c }) node.StartPolling(Slow);
        await entered.Task.WaitAsync(Timeout);
        try
        {
            await b.StopPollingAsync().WaitAsync(Timeout);
            Assert.IsTrue(await Task.Run(() => a.Write(77)).WaitAsync(Timeout));
        }
        finally { release.Set(); }
        await done.Task.WaitAsync(Timeout);
        await Task.WhenAll(a.StopPollingAsync(), c.StopPollingAsync()).WaitAsync(Timeout);
        Assert.AreEqual((short)91, b.Data);
        Assert.AreEqual((short)13, c.Data);
        CollectionAssert.AreEqual(new[] { (7, 3), (7, 1) }, Master.Requests);
    }

    [TestMethod]
    public async Task StopWhileReadingDrainsTheRequestAndRestartDoesNotPublishStaleData()
    {
        var line = new ProtocolTests.Config { Connection = [device] };
        using var a = new ModbusItem<short> { Addr = "5", ParentConfig = line, Data = 99 };
        using var b = new ModbusItem<short> { Addr = "6", ParentConfig = line };
        var entered = Signal();
        using var release = new ManualResetEventSlim();
        Master.ReadResponse = () =>
        {
            if (Master.Requests.Count != 1) return [33];
            entered.TrySetResult();
            if (!release.Wait(Timeout)) throw new TimeoutException();
            return [11, 22];
        };
        var done = Signal();
        var changes = new List<short>();
        using var first = a.Samples.Subscribe(s => changes.Add(s.Value));
        using var second = b.DataChanged.Subscribe(_ => done.TrySetResult());
        lock (device.Groups)
        {
            a.StartPolling(Slow);
            b.StartPolling(Slow);
        }
        await entered.Task.WaitAsync(Timeout);
        var stopped = a.StopPollingAsync();
        Assert.IsFalse(stopped.IsCompleted);
        release.Set();
        await Task.WhenAll(stopped, done.Task).WaitAsync(Timeout);
        Assert.AreEqual((short)99, a.Data);
        Assert.AreEqual((short)22, b.Data);
        Assert.AreEqual(0, changes.Count);
        await b.StopPollingAsync().WaitAsync(Timeout);
        var restarted = Signal();
        using var restart = a.DataChanged.Subscribe(_ => restarted.TrySetResult());
        a.StartPolling(Slow);
        await restarted.Task.WaitAsync(Timeout);
        await a.StopPollingAsync().WaitAsync(Timeout);
        CollectionAssert.AreEqual(new short[] { 33 }, changes);
        CollectionAssert.AreEqual(new[] { (5, 2), (5, 1) }, Master.Requests);
    }
}
