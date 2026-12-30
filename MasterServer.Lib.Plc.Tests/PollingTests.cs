using System.Threading.Channels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests;

[TestClass]
public class PollingTests
{
    [TestMethod]
    public async Task SlowReadPublishesOnlyCompletedSamplesAndRecoversAfterTimeout()
    {
        using var item = new ControlledItem();
        var changes = new List<int>();
        var quality = new List<bool>();
        var samples = new List<PollingSample<int>>();
        using var sampled = item.Samples.Subscribe(samples.Add);
        using var values = item.DataChanged.Subscribe(changes.Add);
        using var status = item.PollingQualityChanged.Subscribe(quality.Add);

        item.StartPolling(TimeSpan.FromMilliseconds(1));
        var first = await item.NextRead();
        Assert.AreEqual(0, changes.Count);
        Assert.AreEqual(0, quality.Count);
        first.SetResult(42);

        // The next request is a barrier: the preceding sample has been processed.
        var slow = await item.NextRead();
        var firstState = item.GetState();
        Assert.AreEqual(samples[0].ReadCompletedAt, firstState.LastReadAt);
        Assert.AreEqual(42, item.Data);
        slow.SetException(new TimeoutException());
        var recovered = await item.NextRead();
        var failed = item.GetState();
        Assert.AreEqual(false, failed.LastPollSucceeded);
        Assert.AreEqual(samples[1].ReadCompletedAt, failed.LastPollAt);
        Assert.AreEqual(firstState.LastReadAt, failed.LastReadAt);
        Assert.AreEqual(42, item.Data);
        CollectionAssert.AreEqual(new[] { true, false }, quality);
        CollectionAssert.AreEqual(new[] { 42 }, changes);

        recovered.SetResult(42);
        var zero = await item.NextRead();
        Assert.AreEqual(true, item.GetState().LastPollSucceeded);
        Assert.AreEqual(samples[2].ReadCompletedAt, item.GetState().LastReadAt);
        CollectionAssert.AreEqual(new[] { true, false, true }, quality);
        CollectionAssert.AreEqual(new[] { 42 }, changes);
        zero.SetResult(0);
        var pending = await item.NextRead();
        var stopped = item.StopPollingAsync();
        Assert.IsFalse(stopped.IsCompleted);
        pending.SetResult(55);
        await stopped.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsFalse(item.IsPolling);
        Assert.AreEqual(0, item.Data);
        Assert.AreEqual(4, samples.Count);
        Assert.AreEqual(samples[3].ReadCompletedAt, item.GetState().LastReadAt);
        Assert.IsInstanceOfType<TimeoutException>(samples[1].Error);
        Assert.IsFalse(samples[1].IsGood);
        Assert.IsTrue(samples[2].IsGood);
        Assert.AreEqual(42, samples[2].Value);
        Assert.IsTrue(samples.All(s => s.ReadCompletedAt != default && s.ReadCompletedAt <= s.Timestamp));
        Assert.IsTrue(samples[2].ReadCompletedAt >= samples[1].ReadCompletedAt);
        CollectionAssert.AreEqual(new[] { 42, 0 }, changes);
    }

    [TestMethod]
    public async Task InFlightReadCannotReplaceNewerCacheAndNextPollCanRefreshIt()
    {
        using var item = new ControlledItem();
        item.StartPolling(TimeSpan.FromMilliseconds(1));
        var first = await item.NextRead();
        item.Data = 42;
        first.SetResult(1);
        var next = await item.NextRead();
        var afterFirst = item.Data;
        next.SetResult(1);
        var last = await item.NextRead();
        var stopped = item.StopPollingAsync();
        last.SetResult(3);
        await stopped.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(42, afterFirst);
        Assert.AreEqual(1, item.Data);
    }

    [TestMethod]
    public async Task ConcurrentRestartsWaitForOldReadAndDiscardItsResult()
    {
        using var item = new ControlledItem();
        var changes = new List<int>();
        using var data = item.DataChanged.Subscribe(changes.Add);
        var interval = TimeSpan.FromMilliseconds(1);
        item.StartPolling(interval);
        var old = await item.NextRead();
        item.StopPolling();
        await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => Task.Run(() => item.StartPolling(interval))));
        Assert.IsTrue(item.IsPolling);
        Assert.AreEqual(1, item.RequestCount);
        old.SetResult(777);
        var current = await item.NextRead();
        current.SetResult(22);
        var last = await item.NextRead();
        item.Dispose();
        last.SetResult(999);
        await item.StopPollingAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(3, item.RequestCount);
        Assert.AreEqual(22, item.Data);
        CollectionAssert.AreEqual(new[] { 22 }, changes);
    }

    [TestMethod]
    public async Task ConfigurationShutdownDrainsPollingBeforeClosingConnection()
    {
        using var item = new ControlledItem();
        var connection = new Modbus.ModbusConnectInfo();
        var config = new ControlledConfig { Point = item, Connection = new() { connection } };
        bool closed = false;
        connection.Session.Connect("endpoint", 0, () =>
            new ConnectionHandle<object>(new object(), () => true, () => closed = true));
        config.InitializeArrayNodes();
        item.StartPolling(TimeSpan.FromMilliseconds(1));
        var pending = await item.NextRead();
        var stopping = config.StopAsync();
        Assert.IsFalse(closed);
        pending.SetResult(20);
        await stopping.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsTrue(closed);
        Assert.AreEqual(0, item.Data);
    }

    private sealed class ControlledConfig : BasePlcConfig
    {
        public DataItem<int> Point { get; set; } = null!;
    }

    [DataTestMethod]
    [DataRow(-1L)]
    [DataRow(0L)]
    [DataRow(2147483648L)]
    public void InvalidIntervalsDoNotStartPolling(long milliseconds)
    {
        using var item = new ControlledItem();
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            item.StartPolling(TimeSpan.FromMilliseconds(milliseconds)));
        Assert.IsFalse(item.IsPolling);
    }

    [TestMethod]
    public void DisposedItemCannotBeRestarted()
    {
        var item = new ControlledItem();
        item.Dispose();
        Assert.ThrowsException<ObjectDisposedException>(() => item.StartPolling(TimeSpan.FromSeconds(1)));
        Assert.IsFalse(item.IsPolling);
    }

    private sealed class ControlledItem : DataItem<int>
    {
        public int RequestCount;
        private readonly Channel<TaskCompletionSource<int>> _reads =
            Channel.CreateUnbounded<TaskCompletionSource<int>>();

        public override Task<int> ReadAsync()
        {
            Interlocked.Increment(ref RequestCount);
            var result = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            _reads.Writer.TryWrite(result);
            return result.Task;
        }

        public Task<TaskCompletionSource<int>> NextRead() =>
            _reads.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    }
}
