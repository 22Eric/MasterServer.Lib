using MasterServer.Lib.Plc.Modbus;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests;

[TestClass]
public class CacheOrderTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private sealed class Counter : DataItem<int>
    {
        private int _value;
        protected override ConnectInfo ResolveConnection() => null!;
        public override int Read(ConnectInfo connection) => CacheRead(++_value);
    }

    private class Pair : ArrayNode<int>
    {
        private int _value;
        protected override ConnectInfo ResolveConnection() => null!;
        public override int[] Read(ConnectInfo connection) => CacheRead(new[] { ++_value, 10 * _value });
        public override bool Write(ConnectInfo connection, int[] data) => false;
    }

    // S7Net 2.4.1 在写成功后直接调用此虚方法，未经过 CacheRead。
    private sealed class LegacyArray : Pair
    {
        public override bool Write(ConnectInfo connection, int[] data)
        {
            UpdateDataItems(data);
            return true;
        }
    }

    [TestMethod]
    public void LegacyArrayCacheUpdateCannotRefreshReadTime()
    {
        using var array = new LegacyArray { DataItems = [new(), new()] };
        array.InitializeDataItems();
        Assert.IsTrue(array.Write(null!, [17]));
        var state = array.GetStates()[0];
        Assert.AreEqual(17, state.Data);
        Assert.AreEqual(PlcDataSource.Local, state.Source);
        Assert.AreEqual(PlcFreshness.Unread, state.GetFreshness(Timeout));
        Assert.IsNull(state.LastWriteAt);
        array.Read();
        var read = array.GetStates()[0];
        Assert.AreEqual(PlcDataSource.Read, read.Source);
        Assert.IsNotNull(read.LastReadAt);
        Assert.IsTrue(array.Write(null!, [18]));
        state = array.GetStates()[0];
        Assert.AreEqual(18, state.Data);
        Assert.AreEqual(read.LastReadAt, state.LastReadAt);
        Assert.AreEqual(read.LastReadValue, state.LastReadValue);
    }

    [TestMethod]
    public async Task ReentrantReadWinsWithoutChangingNotificationOrder()
    {
        using var item = new Counter();
        var events = new List<string>();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var quality = item.PollingQualityChanged.Subscribe(_ => events.Add("quality"));
        using var sample = item.Samples.Subscribe(s =>
        {
            events.Add($"sample {s.Value} cache {item.Data}");
            if (item.TryRead(out var value)) events.Add($"manual {value}");
        });
        using var change = item.DataChanged.Subscribe(value =>
        {
            events.Add($"changed {value}");
            done.TrySetResult();
        });
        item.StartPolling(TimeSpan.FromMinutes(1));
        await done.Task.WaitAsync(Timeout);
        await item.StopPollingAsync().WaitAsync(Timeout);
        CollectionAssert.AreEqual(new[] { "quality", "sample 1 cache 0", "manual 2", "changed 1" }, events);
        Assert.AreEqual(2, item.Data);
        Assert.AreEqual(2, item.GetState().LastReadValue);
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task PendingArrayPreservesNewerChildOrWholeArray(bool wholeArray)
    {
        using var first = new DataItem<int>();
        using var second = new Counter();
        using var pair = new Pair { DataItems = new() { first, second } };
        pair.InitializeDataItems();
        var sampled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        using var sample = pair.Samples.Subscribe(_ =>
        {
            sampled.TrySetResult();
            resume.Wait(Timeout);
        });
        var changed = new TaskCompletionSource<int[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var change = pair.DataChanged.Subscribe(c => changed.TrySetResult(c.NewArray));
        pair.StartPolling(TimeSpan.FromMinutes(1));
        try
        {
            await sampled.Task.WaitAsync(Timeout);
            if (wholeArray) CollectionAssert.AreEqual(new[] { 2, 20 }, pair.Read());
            else Assert.AreEqual(1, second.Read());
        }
        finally { resume.Set(); }
        CollectionAssert.AreEqual(new[] { 1, 10 }, await changed.Task.WaitAsync(Timeout));
        await pair.StopPollingAsync().WaitAsync(Timeout);
        Assert.AreEqual(wholeArray ? 2 : 1, first.Data);
        Assert.AreEqual(wholeArray ? 20 : 1, second.Data);
        Assert.AreEqual(second.Data, second.GetState().LastReadValue);
        Assert.AreEqual(first.GetState().LastPollAt, second.GetState().LastPollAt);
    }

    private sealed class ReentrantPair : Pair
    {
        protected override void OnDataReceived(int[] newData)
        {
            Read();
            base.OnDataReceived(newData);
        }
    }

    [TestMethod]
    public async Task ManualReadInDriverHookKeepsItsOwnOrder()
    {
        using var first = new DataItem<int>();
        using var second = new DataItem<int>();
        using var pair = new ReentrantPair { DataItems = new() { first, second } };
        pair.InitializeDataItems();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var changed = pair.DataChanged.Subscribe(_ => done.TrySetResult());
        pair.StartPolling(TimeSpan.FromMinutes(1));
        await done.Task.WaitAsync(Timeout);
        await pair.StopPollingAsync().WaitAsync(Timeout);
        Assert.AreEqual(2, first.Data);
        Assert.AreEqual(20, second.Data);
    }

    [TestMethod]
    public async Task StopInSamplesDiscardsPendingArray()
    {
        using var child = new DataItem<int> { Data = 7 };
        using var other = new DataItem<int>();
        using var pair = new Pair { DataItems = new() { child, other } };
        pair.InitializeDataItems();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var sample = pair.Samples.Subscribe(_ =>
        {
            pair.StopPolling();
            done.TrySetResult();
        });
        pair.StartPolling(TimeSpan.FromMinutes(1));
        await done.Task.WaitAsync(Timeout);
        await pair.StopPollingAsync().WaitAsync(Timeout);
        Assert.AreEqual(7, child.Data);
        Assert.IsNull(child.GetState().LastReadAt);
    }

    [DataTestMethod]
    [DataRow("missing", "TestShortArray.DataItems")]
    [DataRow("empty", "TestShortArray.DataItems")]
    [DataRow("null-child", "TestShortArray.DataItems[1]")]
    public void BindingReportsInvalidArrayPath(string kind, string path)
    {
        var node = new ModbusArray<short> { Addr = "1" };
        if (kind == "empty") node.DataItems = new();
        if (kind == "null-child") node.DataItems = new() { new(), null! };
        var config = new ProtocolTests.Config { TestShortArray = node };
        var error = Assert.ThrowsException<InvalidOperationException>(config.InitializeArrayNodes);
        StringAssert.Contains(error.Message, path);
        Assert.IsNull(node.ParentConfig);
    }
}
