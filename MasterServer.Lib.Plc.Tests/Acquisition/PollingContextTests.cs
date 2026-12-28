using MasterServer.Lib.Plc.S7Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

[TestClass]
[TestCategory("PlcGroup")]
public class PollingContextTests
{
    [DataTestMethod]
    [DataRow(false, false, false)]
    [DataRow(true, false, false)]
    [DataRow(true, true, false)]
    [DataRow(true, false, true)]
    public async Task StartsAndRestartsUseEachMembersContext(bool grouped, bool reverse, bool suppressB)
    {
        await using var device = new S7Loopback([256, 258]);
        device.Connection.AutoGroupPolling = grouped;
        var line = new ConfigLoadingTests.Line { Connection = [device.Connection] };
        using var a = new S7Item<short> { ParentConfig = line, Addr = "256" };
        using var b = new S7Item<short> { ParentConfig = line, Addr = "258" };
        var owner = new AsyncLocal<string>();
        var interval = TimeSpan.FromMinutes(1);
        for (int round = 1; round <= 2; round++)
        {
            var first = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var second = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var subA = a.Samples.Subscribe(s =>
            {
                first.TrySetResult(owner.Value);
                owner.Value = "changed-by-A";
                throw new InvalidOperationException("observer");
            });
            using var subB = b.Samples.Subscribe(s => second.TrySetResult(owner.Value));
            void Start(S7Item<short> item, string name)
            {
                owner.Value = name + round;
                if (suppressB && item == b)
                {
                    using (ExecutionContext.SuppressFlow()) item.StartPolling(interval);
                }
                else item.StartPolling(interval);
            }
            lock (device.Connection.Groups)
            {
                if (reverse) Start(b, "B");
                Start(a, "A");
                if (!reverse) Start(b, "B");
            }
            try
            {
                var contexts = await Task.WhenAll(first.Task, second.Task).WaitAsync(TimeSpan.FromSeconds(5));
                CollectionAssert.AreEqual(new[] { "A" + round, suppressB ? null : "B" + round }, contexts);
                Assert.AreEqual(round * (grouped ? 1 : 2), device.Reads);
            }
            finally { await Task.WhenAll(a.StopPollingAsync(), b.StopPollingAsync()); }
        }
    }

    [TestMethod]
    public async Task SlowObserverDelaysCreationButNotTheSharedRead()
    {
        await using var device = new S7Loopback([256, 258]);
        device.Connection.AutoGroupPolling = true;
        var line = new ConfigLoadingTests.Line { Connection = [device.Connection] };
        using var a = new S7Item<short> { ParentConfig = line, Addr = "256" };
        using var b = new S7Item<short> { ParentConfig = line, Addr = "258" };
        var done = new TaskCompletionSource<PollingSample<short>>(TaskCreationOptions.RunContinuationsAsynchronously);
        PollingSample<short>? first = null;
        DateTimeOffset released = default;
        using var subA = a.Samples.Subscribe(s =>
        {
            first = s;
            Thread.Sleep(60);
            released = DateTimeOffset.UtcNow;
        });
        using var subB = b.Samples.Subscribe(s => done.TrySetResult(s));
        lock (device.Connection.Groups)
        {
            a.StartPolling(TimeSpan.FromMinutes(1));
            b.StartPolling(TimeSpan.FromMinutes(1));
        }
        try
        {
            var second = await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(1, device.Reads);
            Assert.IsTrue(first!.IsGood && second.IsGood);
            Assert.IsTrue(second.Timestamp >= released && released > first.Timestamp);
            Assert.AreEqual(first.ReadCompletedAt, second.ReadCompletedAt);
            Assert.IsTrue(first.ReadCompletedAt != default && first.ReadCompletedAt <= first.Timestamp);
        }
        finally { await Task.WhenAll(a.StopPollingAsync(), b.StopPollingAsync()); }
    }
}
