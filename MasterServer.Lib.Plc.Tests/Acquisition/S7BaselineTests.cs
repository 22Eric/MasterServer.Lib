using System.Diagnostics;
using System.Reactive.Disposables;
using MasterServer.Lib.Plc.S7Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

[TestClass, DoNotParallelize, TestCategory("PlcBaseline")]
public class S7BaselineTests
{
    private sealed class Line : BasePlcConfig { }

    // 日常验证只检查固定工作量。显式设置时才在相同点表上采集时间分布。
    internal static int Seconds => int.Parse(Environment.GetEnvironmentVariable("PLC_BASELINE_SECONDS") ?? "0");
    internal const int ResponseDelayMs = 15;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(40);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private int originalWorkers, originalIo;

    [TestInitialize]
    public void ReserveLoopbackWorkers()
    {
        // 16 个同步轮询可能同时占住工作线程。同进程的模拟器和 SDK 也要在线程池中收发。
        ThreadPool.GetMinThreads(out originalWorkers, out originalIo);
        if (originalWorkers < 20) ThreadPool.SetMinThreads(20, originalIo);
    }

    [TestCleanup]
    public void RestoreWorkerMinimum()
    {
        if (originalWorkers < 20) ThreadPool.SetMinThreads(originalWorkers, originalIo);
    }

    [DataTestMethod]
    [DataRow(false, "point", 16)]
    [DataRow(false, "array", 1)]
    [DataRow(false, "bytes", 1)]
    [DataRow(false, "multi", 1)]
    [DataRow(true, "point", 16)]
    [DataRow(true, "array", 4)]
    [DataRow(true, "bytes", 4)]
    [DataRow(true, "multi", 1)]
    [DataRow(true, "grouped", 1)]
    public async Task SameTableOverLoopback(bool sparse, string mode, int frames)
    {
        var offsets = Enumerable.Range(0, 16).Select(i => i * 2 + (sparse ? i / 4 * 8 : 0)).ToArray();
        int seconds = Seconds;
        Assert.IsTrue(seconds is >= 0 and <= 300);
        await using var device = new S7Loopback(offsets, seconds > 0 ? ResponseDelayMs : 0);
        var connection = device.Connection;
        var line = new Line { Connection = [connection] };
        using var resources = new CompositeDisposable();
        var groups = new List<Trace>();
        var stop = new List<Func<Task>>();
        var start = new List<Action>();

        if (mode == "point")
        {
            foreach (int offset in offsets)
            {
                var point = new S7Item<short> { ParentConfig = line, Addr = offset.ToString() };
                resources.Add(point);
                var result = point.ReadResult();
                Assert.IsTrue(result.IsSuccess, result.Error?.ToString());
                Assert.AreEqual(S7Loopback.ValueAt(offset), result.Value);
                Assert.AreEqual(result.Value, point.Data);
                var trace = new Trace();
                groups.Add(trace);
                resources.Add(point.Samples.Subscribe(s => trace.Sample(s.IsGood && s.Value == result.Value)));
                start.Add(() => point.StartPolling(Pause));
                stop.Add(point.StopPollingAsync);
            }
        }
        else
        {
            var segments = mode is "array" or "bytes" ? offsets.Chunk(sparse ? 4 : 16) : [offsets];
            foreach (var segment in segments)
            {
                S7Array<short> array = mode == "array"
                    ? new S7Array<short>
                    {
                        Addr = segment[0].ToString(),
                        DataItems = segment.Select(_ => new DataItem<short>()).ToList()
                    }
                    : new SdkGroup(segment, bytes: mode == "bytes", merge: mode != "multi");
                resources.Add(array);
                array.ParentConfig = line;
                array.InitializeDataItems();
                var expected = segment.Select(S7Loopback.ValueAt).ToArray();
                var result = array.ReadResult();
                Assert.IsTrue(result.IsSuccess, result.Error?.ToString());
                CollectionAssert.AreEqual(expected, result.Value);
                CollectionAssert.AreEqual(expected, array.DataItems.Select(p => p.Data).ToArray());
                var trace = new Trace();
                groups.Add(trace);
                resources.Add(array.Samples.Subscribe(s => trace.Sample(s.IsGood && s.Value.SequenceEqual(expected))));
                start.Add(() => array.StartPolling(Pause));
                stop.Add(array.StopPollingAsync);
            }
        }
        Assert.AreEqual(frames, device.Reads);
        Assert.AreEqual(mode switch { "grouped" => 4, "multi" => 16, _ => 1 }, device.LastReadItems);

        using var command = new S7Item<short> { Addr = S7Loopback.Command.ToString() };
        var waits = new List<double>();
        var writes = new List<double>();
        var confirmedTimes = new List<double>();
        using var process = Process.GetCurrentProcess();
        long begin, end, allocated;
        int reads;
        TimeSpan cpu;
        try
        {
            foreach (var run in start) run();
            await Task.WhenAll(groups.Select(g => g.Ready.Task)).WaitAsync(Limit);
            if (seconds > 0) await Task.Delay(500);
            cpu = process.TotalProcessorTime;
            allocated = GC.GetTotalAllocatedBytes();
            reads = device.Reads;
            begin = Stopwatch.GetTimestamp();
            // 写入按绝对时刻安排，错开轮询节拍。上一次尚未读回时，延误计入下一次确认耗时。
            const int spacing = 211;
            for (short value = 1; value <= Math.Max(1, seconds * 1000 / spacing); value++)
            {
                int due = (value - 1) * spacing;
                double delay = due - Stopwatch.GetElapsedTime(begin).TotalMilliseconds;
                if (delay > 0) await Task.Delay(TimeSpan.FromMilliseconds(delay));
                long sent = Stopwatch.GetTimestamp();
                // 在同一把可重入会话锁的入口读时钟，无需给库增加计时钩子。
                bool ok = connection.Session.Execute(() =>
                {
                    waits.Add(Stopwatch.GetElapsedTime(sent).TotalMilliseconds);
                    return command.Write(connection, value);
                });
                writes.Add(Stopwatch.GetElapsedTime(sent).TotalMilliseconds);
                Assert.IsTrue(ok);
                Assert.IsTrue(command.TryRead(connection, out short confirmed));
                Assert.AreEqual(value, confirmed);
                confirmedTimes.Add(Stopwatch.GetElapsedTime(begin).TotalMilliseconds - due);
            }
            var remaining = TimeSpan.FromSeconds(seconds) - Stopwatch.GetElapsedTime(begin);
            if (remaining > TimeSpan.Zero) await Task.Delay(remaining);
            end = Stopwatch.GetTimestamp();
            reads = device.Reads - reads;
            allocated = GC.GetTotalAllocatedBytes() - allocated;
            cpu = process.TotalProcessorTime - cpu;
        }
        finally
        {
            await Task.WhenAll(stop.Select(f => f())).WaitAsync(Limit);
            await line.StopAsync();
        }
        await device.Closed.WaitAsync(Limit);
        Assert.IsFalse(connection.IsConnected());
        Assert.AreEqual(writes.Count, device.Writes);
        Assert.AreEqual(writes.Count, device.Confirmations);
        Assert.IsTrue(groups.All(g => g.Valid), "存在错误质量、字序或值。");
        if (seconds == 0) return;

        var elapsed = Stopwatch.GetElapsedTime(begin, end);
        var periods = groups.SelectMany(g => g.Periods(begin, end)).ToArray();
        var delays = device.Delays.Where(d => d.Start >= begin && d.Start < end).Select(d => d.Milliseconds);
        double onTime = periods.Count(x => x <= 100) * 100.0 / periods.Length;
        Console.WriteLine(FormattableString.Invariant(
            $"sparse={sparse} {mode} s={elapsed.TotalSeconds:F2} reads={reads} rps={reads / elapsed.TotalSeconds:F1} delay={Quantiles(delays)}"));
        Console.WriteLine(FormattableString.Invariant(
            $"n={periods.Length} <=100ms={onTime:F1}% period={Quantiles(periods)} writes={writes.Count} wait={Quantiles(waits)} write={Quantiles(writes)} confirmed={Quantiles(confirmedTimes)}"));
        Console.WriteLine(FormattableString.Invariant(
            $"cpu%={cpu / elapsed * 100 / Environment.ProcessorCount:F2} allocMiB/s={allocated / elapsed.TotalSeconds / 1048576:F2}"));
    }

    private sealed class Trace
    {
        // 每个独立轮询只有一个写入者，等停止后再读取。
        private readonly List<long> times = [];
        internal readonly TaskCompletionSource Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Valid { get; private set; } = true;

        internal void Sample(bool valid)
        {
            times.Add(Stopwatch.GetTimestamp());
            Valid &= valid;
            if (times.Count == 2) Ready.TrySetResult();
        }

        internal IEnumerable<double> Periods(long begin, long end)
        {
            var window = times.Where(t => t >= begin && t < end).ToArray();
            Assert.IsTrue(window.Length >= 2, "采样不足，请延长测量窗口。");
            return window.Zip(window.Skip(1), (a, b) => Stopwatch.GetElapsedTime(a, b).TotalMilliseconds);
        }
    }

    internal static string Quantiles(IEnumerable<double> milliseconds)
    {
        var sorted = milliseconds.Order().ToArray();
        double At(int percent) => sorted[(sorted.Length * percent - 1) / 100];
        return FormattableString.Invariant($"{At(50):F2}/{At(95):F2}/{At(99):F2}");
    }
}
