using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.Modbus.Api;
using MasterServer.Lib.Plc.Modbus.DataConvert;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NModbus;
using System.Reflection;

namespace MasterServer.Lib.Plc.Tests;

[TestClass]
public class ModbusTests
{
    private readonly MemoryConnection _connection = new() { SlaveId = "1" };
    private RecordingMaster Master => (RecordingMaster)_connection.Master;

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ChildReadDuringSamplePreservesFirstArrayReadback(bool grouped)
    {
        _connection.AutoGroupPolling = grouped;
        using var child = new ModbusItem<short> { Addr = "9" };
        using var array = new ModbusArray<short>
        {
            Addr = "1", DataItems = [child], ParentConfig = new Config { Connection = [_connection] }
        };
        array.InitializeDataItems();
        Assert.IsTrue(array.Write(_connection, [42]));
        Master.Registers = [23];
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var sampled = array.Samples.Subscribe(_ =>
        {
            Master.Registers = [99];
            child.Read(_connection);
        });
        using var changed = array.DataChanged.Subscribe(_ => done.TrySetResult());
        array.StartPolling(TimeSpan.FromMinutes(1));
        try { await done.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        finally { await array.StopPollingAsync(); }

        var state = child.GetState();
        Assert.AreEqual((short)99, state.Data);
        Assert.AreEqual((short)99, state.LastReadValue);
        Assert.AreEqual(true, state.LastPollSucceeded);
        Assert.AreEqual(PlcWriteReadback.Mismatched, state.WriteReadback);
        Assert.AreEqual(state.LastPollAt, state.ReadbackAt);
        Master.Registers = [42];
        Assert.IsTrue(array.TryRead(_connection, out _));
        Assert.AreEqual((short)23, child.GetState().ReadbackValue);
        Assert.AreEqual(PlcWriteReadback.Mismatched, child.GetState().WriteReadback);
    }

    [TestMethod]
    public void CustomModbusConnectionRequiresOriginalSlaveAndEndian()
    {
        var connection = new CustomConnection { Address = "memory", SlaveId = "1", Master = _connection.Master };
        using var point = new ModbusItem<short> { Addr = "1" };
        Assert.IsTrue(point.Write(connection, 42));
        connection.SlaveId = "2";
        Assert.IsTrue(point.TryRead(connection, out _));
        Assert.AreEqual(PlcWriteReadback.Pending, point.GetState().WriteReadback);
        connection.SlaveId = "1";
        connection.Endian = ModbusEndian.BigEndian;
        Assert.IsTrue(point.TryRead(connection, out _));
        Assert.AreEqual(PlcWriteReadback.Pending, point.GetState().WriteReadback);
        connection.Endian = ModbusEndian.LittleEndian;
        Assert.IsTrue(point.TryRead(connection, out _));
        Assert.AreEqual(PlcWriteReadback.Matched, point.GetState().WriteReadback);
    }

    [TestMethod]
    public void RegisterWriteRecordsPayloadEvenWhenCallerReusesBufferBeforeReply()
    {
        using var array = ArrayAt<short>("1", 2);
        short[] input = [42];
        Master.BeforeWriteReply = () => input[0] = 11;
        Assert.IsTrue(array.Write(_connection, input));
        Assert.AreEqual((short)11, input[0]);
        Assert.AreEqual((ushort)42, Master.Registers.Single());
        Assert.AreEqual((short)42, array.GetStates()[0].LastWriteValue);
        Assert.IsNull(array.GetStates()[1].LastWriteAt);
    }

    [TestMethod]
    public void CoilWriteUsesOneSnapshotAcrossBlocks()
    {
        using var array = ArrayAt<bool>("0", 1969);
        var input = new bool[1969];
        input[0] = input[^1] = true;
        Master.BeforeWriteReply = () => input[0] = input[^1] = false;
        Assert.IsTrue(array.Write(_connection, input));
        Assert.AreEqual(2, Master.CoilWrites.Count);
        Assert.IsTrue(Master.CoilWrites[0][0]);
        Assert.IsTrue(Master.CoilWrites[1][0]);
        Assert.IsTrue(array.DataItems[0].GetState().LastWriteValue);
        Assert.IsTrue(array.DataItems[^1].GetState().LastWriteValue);
    }

    [TestMethod]
    public void FreshnessUsesOnlySuccessfulReadsAndIsIndependentOfCacheAndWrite()
    {
        using var item = new ModbusItem<short> { Addr = "1" };
        var age = TimeSpan.FromSeconds(3);
        Assert.AreEqual(PlcDataSource.None, item.GetState().Source);
        item.Data = 9;
        Assert.IsTrue(item.Write(_connection, 0));
        var pending = item.GetState();
        Assert.AreEqual(PlcDataSource.Local, pending.Source);
        Assert.AreEqual((short)9, pending.Data);
        Assert.AreEqual(PlcFreshness.Unread, pending.GetFreshness(age));
        Assert.IsNull(pending.LastReadAt);
        Assert.IsNull(pending.LastPollSucceeded);
        Assert.AreEqual(PlcWriteReadback.Pending, pending.WriteReadback);
        Assert.AreEqual((short)0, pending.LastWriteValue);
        Assert.AreEqual(1, Master.Requests.Count);
        Assert.IsTrue(item.ReadResult(_connection).IsSuccess);
        var state = item.GetState();
        var read = state.LastReadAt!.Value;
        Assert.IsTrue(read >= pending.LastWriteAt);
        Assert.AreEqual(PlcWriteReadback.Matched, state.WriteReadback);
        Assert.AreEqual(PlcWriteReadback.Pending, pending.WriteReadback);
        Assert.AreEqual(PlcFreshness.Fresh, state.GetFreshness(age, read + age - TimeSpan.FromTicks(1)));
        Assert.AreEqual(PlcFreshness.Expired, state.GetFreshness(age, read + age));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => state.GetFreshness(TimeSpan.Zero));
        item.Data = 88;
        Master.ReadResponse = () => throw new TimeoutException();
        Assert.IsFalse(item.TryRead(_connection, out _));
        Assert.AreEqual(read, item.GetState().LastReadAt);
        Assert.AreEqual((short)0, item.GetState().LastReadValue);
        Assert.AreEqual((short)88, item.GetState().Data);
    }

    [TestMethod]
    public void ReadbackRequiresSameConnectionAndKeepsFirstResultUntilNextWrite()
    {
        using var item = new ModbusItem<short> { Addr = "1" };
        var other = new MemoryConnection { SlaveId = "1", Id = _connection.Id };
        ((RecordingMaster)other.Master).Registers = [23];
        Assert.IsTrue(item.Write(_connection, 23));
        Assert.AreEqual((short)23, item.Read(other));
        item.Addr = "2";
        Assert.AreEqual((short)23, item.Read(_connection));
        item.Addr = "1";
        _connection.Port++;
        Assert.IsTrue(item.TryRead(_connection, out _));
        Assert.AreEqual(PlcWriteReadback.Pending, item.GetState().WriteReadback);
        _connection.Port--;
        _connection.SlaveId = "2";
        Assert.AreEqual((short)23, item.Read(_connection));
        _connection.SlaveId = "1";
        Master.ReadResponse = () => throw new TimeoutException();
        Assert.IsFalse(item.ReadResult(_connection).IsSuccess);
        Assert.AreEqual(PlcWriteReadback.Pending, item.GetState().WriteReadback);
        Master.ReadResponse = () => [22];
        Assert.IsTrue(item.TryRead(_connection, out _));
        Master.ReadResponse = () => [23];
        Assert.AreEqual((short)23, item.Read(_connection));
        Assert.AreEqual(PlcWriteReadback.Mismatched, item.GetState().WriteReadback);
        Assert.AreEqual((short)22, item.GetState().ReadbackValue);
        Assert.IsTrue(item.Write(_connection, 23));
        Assert.IsNull(item.GetState().ReadbackAt);
        Assert.AreEqual(PlcWriteReadback.Pending, item.GetState().WriteReadback);
    }

    [TestMethod]
    public void ArrayPrefixOnlyTracksWrittenPositionsAndChildReadsCannotConfirmParentWrites()
    {
        using var array = ArrayAt<short>("1", 2);
        using var child = new ModbusItem<short> { Addr = "9" };
        array.DataItems[0] = child;
        array.InitializeDataItems();
        short[] prefix = [12];
        Assert.IsTrue(array.Write(_connection, prefix));
        prefix[0] = 0;
        Assert.AreEqual((short)12, child.Read(_connection));
        Assert.AreEqual(PlcWriteReadback.Pending, child.GetState().WriteReadback);
        Master.Registers = [12, 0];
        Assert.IsTrue(array.ReadResult(_connection).IsSuccess);
        var states = array.GetStates();
        Assert.AreEqual(PlcWriteReadback.Matched, states[0].WriteReadback);
        Assert.AreEqual(PlcWriteReadback.None, states[1].WriteReadback);
        Assert.AreEqual(states[0].LastReadAt, states[1].LastReadAt);
        Assert.IsNull(states[1].LastWriteAt);
    }

    [TestMethod]
    public async Task SelectedConnectionIsUsedForScalarArrayChildAndPolling()
    {
        var other = new MemoryConnection { Id = "B", SlaveId = "2" };
        _connection.Id = "A";
        var deviceB = (RecordingMaster)other.Master;
        using var point = new ModbusItem<short> { Addr = "5", ConnectionId = "B" };
        using var array = ArrayAt<short>("5", 1);
        array.ConnectionId = "B";
        array.DataItems[0] = new ModbusItem<short> { Addr = "5" };
        var config = new ProtocolTests.Config
        {
            Connection = new() { _connection, other }, TestShort = point, TestShortArray = array
        };
        config.InitializeArrayNodes();
        Assert.IsTrue(point.Write(44));
        Assert.AreEqual((short)44, array.Read().Single());
        Assert.AreEqual((short)44, array.DataItems[0].Read());
        Assert.IsTrue(array.Write(new short[] { 99 }));
        Assert.AreEqual((short)99, await point.ReadAsync());
        var changed = new TaskCompletionSource<short>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = point.DataChanged.Subscribe(value => changed.TrySetResult(value));
        point.StartPolling(TimeSpan.FromSeconds(1));
        Assert.AreEqual((short)99, await changed.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        await config.StopAsync();
        Assert.AreEqual(0, Master.Requests.Count);
        Assert.IsTrue(deviceB.Requests.Count >= 6);
        Assert.IsTrue(point.Write(_connection, 7));
        Assert.AreEqual((ushort)7, Master.Registers.Single());
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SampleAlreadyReadBeforeWriteCannotConfirmIt(bool grouped)
    {
        _connection.AutoGroupPolling = grouped;
        Master.Registers = [42];
        using var item = new ModbusItem<short> { Addr = "1",
            ParentConfig = new Config { Connection = [_connection] } };
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var sampled = item.Samples.Subscribe(_ => item.Write(42));
        using var changed = item.DataChanged.Subscribe(_ => done.TrySetResult());
        item.StartPolling(TimeSpan.FromMinutes(1));
        try { await done.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        finally { await item.StopPollingAsync(); }
        Assert.AreEqual(PlcWriteReadback.Pending, item.GetState().WriteReadback);
        Assert.AreEqual((short)42, await item.ReadAsync());
        Assert.AreEqual(PlcWriteReadback.Matched, item.GetState().WriteReadback);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task StopDuringBuiltInReadDiscardsLateValuesAndNotifications(bool batch)
    {
        using var item = new ModbusItem<short> { Addr = "1", Data = 17 };
        using var array = ArrayAt<short>("1", 1);
        array.DataItems[0].Data = 17;
        item.ParentConfig = array.ParentConfig = new Config { Connection = new() { _connection } };
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Master.ReadResponse = () =>
        {
            entered.TrySetResult();
            if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            return new ushort[] { 123 };
        };
        int events = 0;
        using var scalar = item.Samples.Subscribe(_ => events++);
        using var values = array.Samples.Subscribe(_ => events++);
        if (batch) array.StartPolling(TimeSpan.FromMilliseconds(1));
        else item.StartPolling(TimeSpan.FromMilliseconds(1));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var stop = batch ? array.StopPollingAsync() : item.StopPollingAsync();
        Assert.IsFalse(stop.IsCompleted);
        release.Set();
        await stop.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(0, events);
        Assert.AreEqual((short)17, item.Data);
        Assert.AreEqual((short)17, array.DataItems[0].Data);
        Assert.IsNull(item.GetState().LastReadAt);
        Assert.IsNull(array.GetStates()[0].LastPollAt);
    }

    [TestMethod]
    public async Task ArrayNotificationsSeeCompleteSnapshotAndOnlyChangedChildren()
    {
        using var array = ArrayAt<short>("1", 2);
        array.ParentConfig = new Config { Connection = new() { _connection } };
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var changes = new List<string>();
        int count = 0;
        Master.ReadResponse = () => ++count < 3 ? new ushort[] { 11, 12 } : new ushort[] { 11, 0 };
        using var samples = array.Samples.Subscribe(sample => sample.Value[0] = 500);
        using var first = array.DataItems[0].DataChanged.Subscribe(v => changes.Add($"a{v}/{array.DataItems[1].Data}"));
        using var second = array.DataItems[1].DataChanged.Subscribe(v => changes.Add($"b{v}/{array.DataItems[0].Data}"));
        using var parent = array.DataChanged.Subscribe(change =>
        {
            changes.Add($"array{change.ChangeCount}/{array.DataItems[1].Data}");
            if (count == 3)
            {
                array.StopPolling();
                finished.TrySetResult();
            }
        });
        array.StartPolling(TimeSpan.FromMilliseconds(1));
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await array.StopPollingAsync();
        CollectionAssert.AreEqual(new[] { "a11/12", "b12/11", "array2/12", "b0/11", "array1/0" }, changes);
    }

    [TestMethod]
    public void OverflowIsRejectedBeforeFirstBlock()
    {
        var array = ArrayAt<int>("65436", 51);
        Assert.IsFalse(array.Write(_connection, new int[51]));
        Assert.IsFalse(ArrayAt<bool>("63568", 1969).Write(_connection, new bool[1969]));
        Assert.IsFalse(new ModbusItem<int> { Addr = "65535" }.Write(_connection, 1));
        Assert.AreEqual(0, Master.Requests.Count);
    }

    [TestMethod]
    public void DeclaredCapacityIsEnforced()
    {
        var array = ArrayAt<int>("10", 2);
        Assert.IsFalse(array.Write(_connection, new int[3]));
        Assert.IsFalse(array.Write(_connection, Array.Empty<int>()));
        Assert.AreEqual(0, Master.Requests.Count);
        Assert.IsTrue(array.Write(_connection, new[] { 42 }));
    }

    [TestMethod]
    public void LastAddressAndBlockSizesAreExact()
    {
        Assert.IsTrue(ArrayAt<int>("65434", 51).Write(_connection, new int[51]));
        Assert.IsTrue(ArrayAt<bool>("63567", 1969).Write(_connection, new bool[1969]));
        CollectionAssert.AreEqual(new[] { (65434, 100), (65534, 2), (63567, 1968), (65535, 1) }, Master.Requests);
    }

    [TestMethod]
    public void StringsUseUtf8ByteCountAndClearRemainder()
    {
        var item = new ModbusItem<string> { Addr = "14", Length = 1 };
        Assert.IsFalse(item.Write(_connection, "MCPX-OK"));
        Assert.AreEqual(0, Master.Requests.Count);
        item.Length = 4;
        Assert.IsTrue(item.Write(_connection, "中文"));
        Assert.AreEqual("中文", item.Read(_connection));
        Assert.IsTrue(item.Write(_connection, "A"));
        CollectionAssert.AreEqual(new ushort[] { 65, 0, 0, 0 }, Master.Registers);
        Assert.IsTrue(item.Write(_connection, ""));
        CollectionAssert.AreEqual(new ushort[4], Master.Registers);
    }

    [DataTestMethod]
    [DataRow(ModbusEndian.BigEndian, 0x1122, 0x3344)]
    [DataRow(ModbusEndian.LittleEndian, 0x3344, 0x1122)]
    public void ScalarAndArrayUseSameWireOrder(ModbusEndian endian, int first, int second)
    {
        _connection.Endian = endian;
        var expected = new[] { (ushort)first, (ushort)second };
        var item = new ModbusItem<int> { Addr = "1" };
        var array = ArrayAt<int>("1", 1);
        Assert.IsTrue(item.Write(_connection, 0x11223344));
        CollectionAssert.AreEqual(expected, Master.Registers);
        Assert.AreEqual(0x11223344, array.Read(_connection)[0]);
        Assert.IsTrue(array.Write(_connection, new[] { 0x11223344 }));
        CollectionAssert.AreEqual(expected, Master.Registers);
        Assert.AreEqual(0x11223344, item.Read(_connection));
    }

    [TestMethod]
    public void MissingProtocolMustNotAcknowledgeWrites()
    {
        Assert.IsFalse(new DataItem<int>().Write(_connection, 123));
    }

    [TestMethod]
    public void FullAddressSpaceUsesWideOffsets()
    {
        var node = ArrayAt<double>("0", 16384);
        Assert.IsTrue(node.Write(_connection, new double[16384]));
        Assert.AreEqual((65500, 36), Master.Requests.Last());
        Assert.AreEqual(65536, Master.Requests.Sum(request => request.Count));
    }

    [TestMethod]
    public void ReadOverflowAndShortResponseDoNotReplaceCache()
    {
        var array = ArrayAt<int>("65436", 51);
        Assert.IsFalse(array.TryRead(_connection, out _));
        Assert.AreEqual(0, Master.Requests.Count);
        array.Addr = "0";
        array.DataItems[0].Data = 7;
        Master.Registers = new ushort[99];
        Assert.IsFalse(array.TryRead(_connection, out _));
        Assert.AreEqual(7, array.DataItems[0].Data);
        Assert.AreEqual(1, Master.Requests.Count);
    }

    [TestMethod]
    public void DisconnectedMasterCannotReturnDataOrAcknowledgeWrites()
    {
        _connection.Online = false;
        using var item = new ModbusItem<short> { Addr = "5", Data = 19 };
        using var array = ArrayAt<short>("5", 1);
        Assert.IsFalse(item.TryRead(_connection, out _));
        Assert.AreEqual((short)19, item.Data);
        Assert.IsFalse(item.Write(_connection, 1));
        Assert.IsFalse(array.TryRead(_connection, out _));
        Assert.ThrowsException<IOException>(() => array.Write(_connection, new short[] { 1 }));
        Assert.AreEqual(0, Master.Requests.Count);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(3)]
    public void WrongSizeLastBlockCannotPartiallyUpdateArray(int responseLength)
    {
        using var array = ArrayAt<short>("65434", 102);
        foreach (var item in array.DataItems) item.Data = 17;
        Master.ReadResponse = () => new ushort[Master.Requests.Count == 1 ? 100 : responseLength];

        Assert.IsFalse(array.TryRead(_connection, out _));
        CollectionAssert.AreEqual(new[] { (65434, 100), (65534, 2) }, Master.Requests);
        Assert.IsTrue(array.DataItems.All(item => item.Data == 17));
    }

    [TestMethod]
    public void CoilReadSplitsAtProtocolLimitAndIncludesLastAddress()
    {
        using var array = ArrayAt<bool>("63535", 2001);
        Master.CoilResponse = count => Enumerable.Repeat(count == 1, count).ToArray();
        Assert.IsTrue(array.TryRead(_connection, out var bits));
        CollectionAssert.AreEqual(new[] { (63535, 2000), (65535, 1) }, Master.Requests);
        Assert.AreEqual(2001, bits.Length);
        Assert.IsFalse(bits[1999]);
        Assert.IsTrue(bits[2000]);
        Assert.IsTrue(array.DataItems.Last().Data);
        array.Addr = "63536";
        Assert.IsFalse(array.TryRead(_connection, out _));
        Assert.AreEqual(2, Master.Requests.Count);
    }

    [TestMethod]
    public void FixedFloatingPointVectorsUseHighWordFirst()
    {
        _connection.Endian = ModbusEndian.BigEndian;
        var singles = ArrayAt<float>("10", 1);
        Assert.IsTrue(singles.Write(_connection, new[] { 1.0f }));
        CollectionAssert.AreEqual(new ushort[] { 0x3F80, 0 }, Master.Registers);
        Assert.AreEqual(1.0f, singles.Read(_connection).Single());
        var doubles = ArrayAt<double>("10", 1);
        Assert.IsTrue(doubles.Write(_connection, new[] { 1.0 }));
        CollectionAssert.AreEqual(new ushort[] { 0x3FF0, 0, 0, 0 }, Master.Registers);
        Assert.AreEqual(1.0, new ModbusItem<double> { Addr = "10" }.Read(_connection));
    }

    [TestMethod]
    public void BoolConversionHonorsSourceOffset()
    {
        var bits = ModbusConvert.GetBools(new ushort[] { 0, 5 }, 1, 1);
        CollectionAssert.AreEqual(new[] { true, false, true }, bits.Take(3).ToArray());
    }

    [TestMethod]
    public void FailedSecondBlockIsNotAcknowledgedOrRetried()
    {
        var node = ArrayAt<short>("100", 101);
        Master.FailAt = 200;
        Assert.ThrowsException<TimeoutException>(() => node.Write(_connection, new short[101]));
        Assert.IsTrue(node.GetStates().All(s => s.LastWriteAt == null));
        CollectionAssert.AreEqual(new[] { (100, 100), (200, 1) }, Master.Requests);
    }

    [TestMethod]
    public async Task CheckedReadDistinguishesFailureFromValidZero()
    {
        using var item = new ModbusItem<short> { Addr = "5", Data = 12,
            ParentConfig = new Config { Connection = new() { _connection } } };
        Master.ReadResponse = () => throw new TimeoutException();
        Assert.AreEqual((short)0, item.Read());
        Assert.IsFalse(item.TryRead(out _));
        await Assert.ThrowsExceptionAsync<TimeoutException>(() => item.ReadAsync());
        Assert.AreEqual((short)12, item.Data);
        Master.ReadResponse = () => new ushort[] { 0 };
        Assert.IsTrue(item.TryRead(out var value));
        Assert.AreEqual((short)0, value);
        Assert.AreEqual(value, item.Data);
    }

    [TestMethod]
    public async Task PollingReportsFailureAndSameValueRecoveryWithoutPublishingFalseZero()
    {
        using var item = new ModbusItem<short> { Addr = "5",
            ParentConfig = new Config { Connection = new() { _connection } } };
        int sample = 0;
        Master.ReadResponse = () => ++sample switch
        {
            1 or 4 => new ushort[] { 42 },
            2 or 3 => throw new TimeoutException(),
            _ => new ushort[] { 0 }
        };
        var changes = new List<short>();
        var quality = new List<bool>();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var status = item.PollingQualityChanged.Subscribe(quality.Add);
        using var data = item.DataChanged.Subscribe(value =>
        {
            changes.Add(value);
            if (sample >= 5) completed.TrySetResult();
        });
        item.StartPolling(TimeSpan.FromMilliseconds(5));
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        item.StopPolling();
        CollectionAssert.AreEqual(new short[] { 42, 0 }, changes);
        CollectionAssert.AreEqual(new[] { true, false, true }, quality);
    }

    [TestMethod]
    public void InvalidStringRangeDoesNotSubmitEvenAPrefix()
    {
        var item = new ModbusItem<string> { Addr = "65535", Length = 2 };
        Assert.IsFalse(item.Write(_connection, "A"));
        item.Length = 0;
        Assert.IsFalse(item.Write(_connection, ""));
        Assert.AreEqual(0, Master.Requests.Count);
    }

    [TestMethod]
    public async Task ArrayFailurePreservesLastGoodSnapshot()
    {
        using var array = ArrayAt<short>("5", 1);
        array.ParentConfig = new Config { Connection = new() { _connection } };
        var changes = new List<short>();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int reads = 0;
        Master.ReadResponse = () => ++reads == 1 ? new ushort[] { 17 } : throw new TimeoutException();
        using var status = array.PollingQualityChanged.Subscribe(good =>
        {
            if (!good) failed.TrySetResult();
        });
        using var data = array.DataChanged.Subscribe(change => changes.Add(change.NewArray.Single()));
        array.StartPolling(TimeSpan.FromMilliseconds(5));
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsTrue(array.IsPolling);
        array.StopPolling();
        Assert.IsFalse(array.IsPolling);
        CollectionAssert.AreEqual(new short[] { 17 }, changes);
        Assert.AreEqual((short)17, array.DataItems[0].Data);
    }

    [TestMethod]
    public void ReadResultDistinguishesZeroFalseTimeoutAndOffline()
    {
        using var point = new ModbusItem<short> { Addr = "4" };
        using var coil = new ModbusItem<bool> { Addr = "5" };
        Master.Registers = new ushort[] { 0 };
        Master.CoilResponse = _ => new[] { false };
        var zero = point.ReadResult(_connection);
        var off = coil.ReadResult(_connection);
        Assert.IsTrue(zero.IsSuccess && off.IsSuccess);
        Assert.AreEqual((short)0, zero.Value);
        Assert.IsFalse(off.Value);
        Assert.AreEqual(PlcReadFailure.Binding, point.ReadResult().Failure);
        Assert.AreEqual(PlcReadFailure.Binding, point.ReadResult(null!).Failure);
        Assert.IsTrue(point.TryRead(_connection, out _));

        point.Data = 17;
        var wrapped = new IOException("read", new TimeoutException());
        Master.ReadResponse = () => throw wrapped;
        var failed = point.ReadResult(_connection);
        Assert.IsFalse(failed.IsSuccess);
        Assert.AreEqual(PlcReadFailure.Timeout, failed.Failure);
        Assert.AreSame(wrapped, failed.Error);
        Master.ReadResponse = () => throw new System.Net.Sockets.SocketException(
            (int)System.Net.Sockets.SocketError.TimedOut);
        Assert.AreEqual(PlcReadFailure.Timeout, point.ReadResult(_connection).Failure);
        Assert.IsFalse(point.TryRead(_connection, out _));
        Assert.AreEqual((short)0, point.Read(_connection));
        _connection.Online = false;
        Assert.AreEqual(PlcReadFailure.Communication, point.ReadResult(_connection).Failure);
        Assert.AreEqual((short)17, point.Data);
    }

    [TestMethod]
    public void ArrayReadResultPreflightsAndRetainsLastGoodValues()
    {
        using var array = ArrayAt<short>("65535", 2);
        Assert.AreEqual(PlcReadFailure.Binding, array.ReadResult().Failure);
        Assert.AreEqual(PlcReadFailure.Binding,
            array.ReadResult(new MasterServer.Lib.Plc.Mc.McConnectInfo()).Failure);
        var invalid = array.ReadResult(_connection);
        Assert.AreEqual(PlcReadFailure.Configuration, invalid.Failure);
        Assert.IsInstanceOfType<PlcConfigException>(invalid.Error);
        Assert.AreEqual(0, Master.Requests.Count);

        array.Addr = "0";
        array.ParentConfig = new Config { Connection = new() { _connection } };
        Master.Registers = new ushort[] { 0, 7 };
        var read = array.ReadResult();
        Assert.IsTrue(read.IsSuccess);
        CollectionAssert.AreEqual(new short[] { 0, 7 }, read.Value);
        Master.ReadResponse = () => throw new TimeoutException();
        Assert.AreEqual(PlcReadFailure.Timeout, array.ReadResult().Failure);
        Assert.ThrowsException<TimeoutException>(() => array.Read(_connection));
        Assert.IsFalse(array.TryRead(_connection, out _));
        Assert.AreEqual((short)7, array.DataItems[1].Data);
    }

    private sealed class Config : BasePlcConfig { }

    private static ModbusArray<T> ArrayAt<T>(string address, int length) where T : struct
    {
        var node = new ModbusArray<T> { Addr = address, DataItems = Enumerable.Range(0, length)
            .Select(_ => new DataItem<T>()).ToList() };
        node.InitializeDataItems();
        return node;
    }

    [UseModbusConnector(typeof(MemoryConnector))]
    private sealed class MemoryConnection : ModbusConnectInfo
    {
        public MemoryConnection()
        {
            Address = "127.0.0.1";
            Port = 502;
        }

        public IModbusMaster Master { get; } = DispatchProxy.Create<IModbusMaster, RecordingMaster>();
        public bool Online { get; set; } = true;
        public override bool IsConnected() => Online;
    }

    [UseModbusConnector(typeof(MemoryConnector))]
    private sealed class CustomConnection : BaseModbusConnectInfo
    {
        public required IModbusMaster Master { get; init; }
        public override bool IsConnected() => true;
    }

    private sealed class MemoryConnector : IModbusConnector
    {
        public static MemoryConnector Instance { get; } = new();
        public bool Connected(BaseModbusConnectInfo conn) => conn.IsConnected();
        public IModbusMaster Connect(BaseModbusConnectInfo conn) =>
            conn is CustomConnection custom ? custom.Master : ((MemoryConnection)conn).Master;
    }

    public class RecordingMaster : DispatchProxy
    {
        public List<(int Address, int Count)> Requests { get; } = new();
        public ushort[] Registers { get; set; } = Array.Empty<ushort>();
        public Func<ushort[]>? ReadResponse { get; set; }
        public Func<int, bool[]>? CoilResponse { get; set; }
        public ushort? FailAt { get; set; }
        public Action? BeforeWriteReply { get; set; }
        public List<bool[]> CoilWrites { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (Requests.Count >= 1000) throw new InvalidOperationException("分块计数可能已回绕。");
            var address = (ushort)args![1]!;
            if (targetMethod!.Name == nameof(IModbusMaster.ReadCoils))
            {
                var count = (ushort)args[2]!;
                Requests.Add((address, count));
                return CoilResponse?.Invoke(count) ?? throw new InvalidOperationException();
            }
            if (targetMethod.Name == nameof(IModbusMaster.ReadHoldingRegisters))
            {
                Requests.Add((address, (ushort)args[2]!));
                return ReadResponse?.Invoke() ?? Registers;
            }
            if (targetMethod.Name is nameof(IModbusMaster.WriteMultipleRegisters) or nameof(IModbusMaster.WriteMultipleCoils))
            {
                Requests.Add((address, ((Array)args[2]!).Length));
                if (address == FailAt) throw new TimeoutException();
                if (args[2] is ushort[] words) Registers = words;
                if (args[2] is bool[] bits) CoilWrites.Add(bits);
                BeforeWriteReply?.Invoke();
                return null;
            }
            throw new NotSupportedException(targetMethod.Name);
        }
    }
}
