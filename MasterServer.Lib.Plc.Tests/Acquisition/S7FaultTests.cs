using System.Diagnostics;
using System.Threading.Channels;
using MasterServer.Lib.Plc.S7Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

[TestClass, DoNotParallelize, TestCategory("PlcBaseline")]
public class S7FaultTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task LostWriteAcknowledgementRequiresReadBackWithoutReplay()
    {
        await using var device = new S7Loopback([]) { DropWriteReply = true };
        using var point = new S7Item<short> { Addr = S7Loopback.Command.ToString(), Data = 7 };
        Assert.IsFalse(point.Write(device.Connection, 23));
        Assert.AreEqual((short)7, point.Data);
        Assert.IsTrue(point.TryRead(device.Connection, out short confirmed));
        Assert.AreEqual((short)23, confirmed);
        Assert.AreEqual(confirmed, point.Data);
        Assert.AreEqual(PlcWriteReadback.None, point.GetState().WriteReadback);
        Assert.IsNull(point.GetState().LastWriteAt);
        Assert.AreEqual(1, device.Writes);
        Assert.AreEqual(1, device.Confirmations);
    }

    [TestMethod]
    public async Task PduLimitsSplitBytesButRejectExcessVariablesBeforeTransmission()
    {
        int[] offsets = Enumerable.Range(0, 112).Select(i => 256 + i * 2).ToArray();
        await using var device = new S7Loopback(offsets);
        using var bytes = new SdkGroup(offsets, bytes: true, merge: true);
        var result = bytes.ReadResult(device.Connection);
        Assert.IsTrue(result.IsSuccess, result.Error?.ToString());
        CollectionAssert.AreEqual(offsets.Select(S7Loopback.ValueAt).ToArray(), result.Value);
        Assert.AreEqual(2, device.Reads); // 224 字节，240 - 18 = 222 字节/帧。
        using var fits = new SdkGroup(offsets[..18], bytes: false, merge: false);
        Assert.IsTrue(fits.ReadResult(device.Connection).IsSuccess);
        Assert.AreEqual(3, device.Reads);
        using var multi = new SdkGroup(offsets[..19], bytes: false, merge: false);
        Assert.AreEqual(PlcReadFailure.Communication, multi.ReadResult(device.Connection).Failure);
        Assert.AreEqual(3, device.Reads); // 请求 19 + 19 * 12 超限。
        using var tooLong = new SdkGroup(offsets, bytes: false, merge: true);
        Assert.AreEqual(PlcReadFailure.Communication, tooLong.ReadResult(device.Connection).Failure);
        Assert.AreEqual(3, device.Reads); // 一个连续段的响应 14 + 4 + 224 也会超限。
    }

    [TestMethod]
    public async Task InvalidMiddleAddressDoesNotPublishPartialValuesOrOverwriteCache()
    {
        int[] offsets = [0, 2, 16, 18, 32, 34];
        await using var device = new S7Loopback(offsets) { BadAddress = 16 };
        using var group = new SdkGroup(offsets, bytes: false, merge: true);
        foreach (var child in group.DataItems) child.Data = 42;
        var failed = group.ReadResult(device.Connection);
        Assert.AreEqual(PlcReadFailure.Communication, failed.Failure);
        Assert.IsNull(failed.Value);
        Assert.IsTrue(group.DataItems.All(p => p.Data == 42));
        device.BadAddress = -1;
        var recovered = group.ReadResult(device.Connection);
        Assert.IsTrue(recovered.IsSuccess, recovered.Error?.ToString());
        CollectionAssert.AreEqual(offsets.Select(S7Loopback.ValueAt).ToArray(), recovered.Value);
        Assert.AreEqual(2, device.Reads);
    }

    private sealed class Pair : BasePlcConfig
    {
        public required ArrayNode<short> A { get; init; }
        public required ArrayNode<short> B { get; init; }
    }

    [TestMethod]
    public async Task OfflineDeviceRecoversSameValuesWhilePeerKeepsSamplingAndStopDropsPendingRead()
    {
        int[] offsets = [0, 2, 16, 18];
        var expected = offsets.Select(S7Loopback.ValueAt).ToArray();
        bool measure = S7BaselineTests.Seconds > 0;
        int delay = measure ? S7BaselineTests.ResponseDelayMs : 0;
        await using var first = new S7Loopback(offsets, delay);
        await using var second = new S7Loopback(offsets, delay);
        first.Connection.Id = "A";
        second.Connection.Id = "B";
        first.Connection.ReConnectSeconds = 0.1;
        using var a = new SdkGroup(offsets, false, true) { ConnectionId = "A" };
        using var b = new SdkGroup(offsets, false, true) { ConnectionId = "B" };
        var line = new Pair { A = a, B = b, Connection = [first.Connection, second.Connection] };
        line.InitializeArrayNodes();
        var quality = new List<bool>();
        var changes = new List<short[]>();
        var samples = Channel.CreateUnbounded<PollingSample<short[]>>();
        var peer = Channel.CreateUnbounded<long>();
        using var status = a.PollingQualityChanged.Subscribe(quality.Add);
        using var changed = a.DataChanged.Subscribe(c => changes.Add(c.NewArray));
        using var sampled = a.Samples.Subscribe(s => samples.Writer.TryWrite(s));
        using var other = b.Samples.Subscribe(s => peer.Writer.TryWrite(
            s.IsGood && s.Value.SequenceEqual(expected) ? Stopwatch.GetTimestamp() : -1));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var deadline = new CancellationTokenSource(measure ? TimeSpan.FromSeconds(30) : Limit);
        var token = deadline.Token;
        var pause = TimeSpan.FromMilliseconds(measure ? 40 : 10);
        try
        {
            a.StartPolling(pause);
            b.StartPolling(pause);
            var initial = await samples.Reader.ReadAsync(token);
            Assert.IsTrue(initial.IsGood);
            CollectionAssert.AreEqual(expected, initial.Value);
            first.Offline = true;
            while ((await samples.Reader.ReadAsync(token)).IsGood) { }
            CollectionAssert.AreEqual(expected, a.DataItems.Select(p => p.Data).ToArray());
            long down = Stopwatch.GetTimestamp();
            var times = new List<long>();
            while (times.Count < (measure ? 101 : 3))
            {
                long t = await peer.Reader.ReadAsync(token);
                Assert.IsTrue(t > 0, "设备 B 出现坏质量或值错误。");
                if (t >= down) times.Add(t);
            }
            await samples.Reader.ReadAsync(token);
            Assert.IsTrue(a.GetStates().All(s => s.LastPollSucceeded == false && s.LastReadAt.HasValue));
            long online = Stopwatch.GetTimestamp();
            first.Offline = false;
            PollingSample<short[]> next;
            do { next = await samples.Reader.ReadAsync(token); } while (!next.IsGood);
            var recovery = Stopwatch.GetElapsedTime(online);
            CollectionAssert.AreEqual(expected, next.Value);

            first.BeforeReply = () => { entered.TrySetResult(); return release.Task; };
            await entered.Task.WaitAsync(token);
            Assert.IsTrue(a.GetStates().All(s => s.LastPollSucceeded == true && s.LastReadAt >= next.ReadCompletedAt));
            while (samples.Reader.TryRead(out _)) { }
            a.DataItems[0].Data = 77;
            long stopping = Stopwatch.GetTimestamp();
            var stopped = line.StopAsync();
            Assert.IsFalse(stopped.IsCompleted);
            release.TrySetResult();
            await stopped.WaitAsync(token);
            await Task.WhenAll(first.Closed, second.Closed).WaitAsync(token);
            var shutdown = Stopwatch.GetElapsedTime(stopping);
            Assert.IsFalse(first.Connection.IsConnected() || second.Connection.IsConnected());
            Assert.IsFalse(samples.Reader.TryRead(out _));
            Assert.AreEqual((short)77, a.DataItems[0].Data);
            CollectionAssert.AreEqual(new[] { true, false, true }, quality);
            Assert.AreEqual(1, changes.Count);
            var periods = times.Zip(times.Skip(1), (x, y) => Stopwatch.GetElapsedTime(x, y).TotalMilliseconds);
            Console.WriteLine(FormattableString.Invariant(
                $"offlineMs={Stopwatch.GetElapsedTime(down, online).TotalMilliseconds:F2} peer={S7BaselineTests.Quantiles(periods)} recoveryMs={recovery.TotalMilliseconds:F2} shutdownMs={shutdown.TotalMilliseconds:F2} open=0"));
        }
        finally
        {
            release.TrySetResult();
            await line.StopAsync();
        }
    }
}
