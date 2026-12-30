using System.Diagnostics;
using MasterServer.Lib.Plc.Modbus;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NModbus;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

[TestClass, DoNotParallelize, TestCategory("PlcField")]
public class ModbusFieldTests
{
    [DataTestMethod]
    [DataRow(false, 0)]
    [DataRow(true, 0)]
    [DataRow(true, 32)]
    [DataRow(true, 20)]
    public async Task ShortDeviceLimitCanRejectAnOtherwiseContiguousRead(bool grouped, int limit)
    {
        await using var device = new ModbusFieldDevice { RegisterLimit = 32 };
        device.Connection.AutoGroupPolling = grouped;
        device.Connection.MaxPollingGroupLength = (ushort)limit;
        var line = new ProtocolTests.Config { Connection = [device.Connection] };
        ModbusArray<short> Block(ushort address)
        {
            var node = new ModbusArray<short>
            {
                Addr = address.ToString(), ParentConfig = line,
                DataItems = Enumerable.Range(0, 20).Select(_ => new DataItem<short> { Data = -1 }).ToList()
            };
            node.InitializeDataItems();
            device.Map(false, address, 20, () => device.Store.HoldingRegisters.WritePoints(address,
                Enumerable.Range(address, 20).Select(i => (ushort)i).ToArray()));
            return node;
        }

        using var first = Block(100);
        using var second = Block(120);
        var a = new TaskCompletionSource<PollingSample<short[]>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var b = new TaskCompletionSource<PollingSample<short[]>>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var left = first.Samples.Subscribe(s => a.TrySetResult(s));
        using var right = second.Samples.Subscribe(s => b.TrySetResult(s));
        lock (device.Connection.Groups)
        {
            first.StartPolling(TimeSpan.FromMinutes(1));
            second.StartPolling(TimeSpan.FromMinutes(1));
        }
        var samples = await Task.WhenAll(a.Task, b.Task).WaitAsync(TimeSpan.FromSeconds(10));
        await Task.WhenAll(first.StopPollingAsync(), second.StopPollingAsync()).WaitAsync(TimeSpan.FromSeconds(5));
        if (grouped && limit == 0)
        {
            Assert.AreEqual(1, device.Rejected);
            Assert.AreEqual(0, device.Reads);
            Assert.IsTrue(samples.All(s => s.Error is SlaveException { SlaveExceptionCode: SlaveExceptionCodes.IllegalDataValue }));
            Assert.IsTrue(first.DataItems.Concat(second.DataItems).All(item => item.Data == -1));
        }
        else
        {
            Assert.AreEqual(0, device.Rejected);
            Assert.AreEqual(2, device.Reads);
            Assert.IsTrue(samples.All(s => s.IsGood));
            CollectionAssert.AreEqual(Enumerable.Range(100, 40).Select(i => (short)i).ToArray(),
                samples.SelectMany(s => s.Value).ToArray());
        }
    }

    [TestMethod]
    public async Task SilentReadTimesOutAndTheGroupRecoversOnANewConnection()
    {
        await using var device = new ModbusFieldDevice { SilentRead = 2 };
        device.Connection.TimeOut = 500;
        device.Connection.ReConnectSeconds = 0;
        var line = new ProtocolTests.Config { Connection = [device.Connection] };
        using var a = new ModbusItem<ushort> { Addr = "10", ParentConfig = line };
        using var b = new ModbusItem<ushort> { Addr = "11", ParentConfig = line };
        ushort round = 0;
        device.Map(false, 10, 2, () => device.Store.HoldingRegisters.WritePoints(10, [++round, (ushort)(round + 10)]));
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var values = new List<ushort>();
        var quality = new List<bool>();
        var cached = new List<ushort>();
        using var changes = a.DataChanged.Subscribe(values.Add);
        using var status = b.PollingQualityChanged.Subscribe(quality.Add);
        using var samples = b.Samples.Subscribe(s =>
        {
            if (!s.IsGood) cached.AddRange([a.Data, b.Data]);
        });
        using var last = b.DataChanged.Subscribe(value =>
        {
            if (value != 13) return;
            a.StopPolling();
            b.StopPolling();
            done.TrySetResult();
        });
        lock (device.Connection.Groups)
        {
            a.StartPolling(TimeSpan.FromMilliseconds(10));
            b.StartPolling(TimeSpan.FromMilliseconds(10));
        }
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Task.WhenAll(a.StopPollingAsync(), b.StopPollingAsync()).WaitAsync(TimeSpan.FromSeconds(5));
        CollectionAssert.AreEqual(new ushort[] { 1, 3 }, values);
        CollectionAssert.AreEqual(new ushort[] { 1, 11 }, cached);
        CollectionAssert.AreEqual(new[] { true, false, true }, quality);
        Assert.AreEqual(3, device.Reads);
        Assert.AreEqual(2, device.Connections);
    }

    [TestMethod]
    public async Task RepeatedDisconnectsKeepTheLastValueAndReopenOnlyOneSession()
    {
        int cycles = int.Parse(Environment.GetEnvironmentVariable("PLC_RECONNECT_CYCLES") ?? "10");
        Assert.IsTrue(cycles is >= 1 and <= 1000);
        await using var device = new ModbusFieldDevice();
        var connection = device.Connection;
        connection.ReConnectSeconds = 0;
        using var point = new ModbusItem<ushort> { Addr = ModbusFieldDevice.Command.ToString() };
        using var process = Process.GetCurrentProcess();
        for (ushort i = 0; i <= cycles; i++)
        {
            if (i > 0)
            {
                device.Offline = true;
                Assert.IsFalse(point.TryRead(connection, out _));
                Assert.IsFalse(connection.IsConnected());
                Assert.AreEqual((ushort)(i - 1), point.Data);
                device.Offline = false;
            }
            device.Store.HoldingRegisters.WritePoints(ModbusFieldDevice.Command, [i]);
            Assert.IsTrue(point.TryRead(connection, out var actual));
            Assert.AreEqual(i, actual);
            Assert.AreEqual(i + 1, device.Connections);
            Assert.AreEqual(1, device.Active);
            if (cycles >= 100 && i % 100 == 0)
            {
                process.Refresh();
                Console.WriteLine($"reconnects={i} handles={process.HandleCount} privateBytes={process.PrivateMemorySize64}");
            }
        }
        Assert.AreEqual(cycles + 1, device.ReadBacks);
    }

    [TestMethod]
    public async Task UncertainWriteIsReadBackOnNewSessionWithoutReplay()
    {
        await using var device = new ModbusFieldDevice { LoseWriteReply = true };
        device.Connection.ReConnectSeconds = 0;
        using var command = new ModbusItem<ushort> { Addr = ModbusFieldDevice.Command.ToString(), Data = 17 };
        Assert.IsFalse(command.Write(device.Connection, 42));
        Assert.AreEqual((ushort)17, command.Data);
        Assert.IsTrue(command.TryRead(device.Connection, out var confirmed));
        Assert.AreEqual((ushort)42, confirmed);
        Assert.AreEqual(1, device.Writes[0]);
        Assert.AreEqual(1, device.ReadBacks);
        Assert.AreEqual(2, device.Connections);
    }

    [TestMethod]
    public Task MixedSubscriptionsKeepTheirCacheAndRecoverUnderConcurrentWrites() =>
        ExerciseAsync("PLC_FIELD_SECONDS", fragmented: false);

    [TestMethod]
    public Task TemplateLimitKeepsStateAndReadbackAcrossOutages() =>
        ExerciseAsync("PLC_TEMPLATE_SECONDS", fragmented: false, limit: 32);

    [TestMethod]
    public Task FragmentedSubscriptionsKeepTheirCacheAndRecoverUnderConcurrentWrites() =>
        ExerciseAsync("PLC_FRAGMENTED_SECONDS", fragmented: true);

    [TestMethod]
    public Task LimitedGroupsKeepTheirCacheAndRecoverUnderConcurrentWrites() =>
        ExerciseAsync("PLC_LIMITED_SECONDS", fragmented: true, limit: 16);

    private static async Task ExerciseAsync(string variable, bool fragmented, ushort limit = 0)
    {
        int seconds = int.Parse(Environment.GetEnvironmentVariable(variable) ?? "0");
        Assert.IsTrue(seconds == 0 || seconds is >= 20 and <= 86400);
        bool timed = seconds > 0;
        // 三个同步采集循环、两个写入者和回环从站共享同一测试进程。
        ThreadPool.GetMinThreads(out int workers, out int io);
        if (workers < 8) ThreadPool.SetMinThreads(8, io);
        try { await RunAsync(seconds, timed, fragmented, limit); }
        finally { if (workers < 8) ThreadPool.SetMinThreads(workers, io); }
        if (timed)
        {
            // 仅在计时测试结束且主从站都已释放后检查回收情况，不干扰采集与排队测量。
            using var process = Process.GetCurrentProcess();
            long heap = GC.GetTotalMemory(true);
            Console.WriteLine(FormattableString.Invariant($"afterStop handles={process.HandleCount} threads={process.Threads.Count} heapMiB={heap / 1048576.0:F1} privateMiB={process.PrivateMemorySize64 / 1048576.0:F1}"));
        }
    }

    private static async Task RunAsync(int seconds, bool timed, bool fragmented, ushort limit)
    {
        await using var device = new ModbusFieldDevice(timed)
        {
            RegisterLimit = limit == 0 ? (ushort)100 : limit,
            SimulateDelay = timed && Environment.GetEnvironmentVariable("PLC_FIELD_NO_DELAY") != "1"
        };
        device.Connection.MaxPollingGroupLength = limit;
        using var table = new ModbusFieldTable(device, timed, fragmented);
        Assert.AreEqual(500, table.Points);
        int expectedSegments = (fragmented, limit) switch
        {
            (false, 0) => 22,
            (false, 32) => 5 + 11 + 15,
            (true, 0) => 89,
            (true, 16) => 95,
            _ => throw new InvalidOperationException("未定义该模拟点表的期望分段数。")
        };
        Assert.AreEqual(expectedSegments, device.SegmentCount);
        using var finish = new CancellationTokenSource();
        var writers = new[] { new Writer(0), new Writer(1) };
        using var process = Process.GetCurrentProcess();
        int outages = 0;
        long start = Stopwatch.GetTimestamp();
        void Report(string text)
        {
            Console.WriteLine(text);
            if (timed)
                File.AppendAllText(Path.Combine(AppContext.BaseDirectory, $"plc-field-{Environment.ProcessId}.txt"),
                    text + Environment.NewLine);
        }

        Report($"points={table.Points} segments={device.SegmentCount} seconds={seconds} jitter={device.SimulateDelay} limit={limit}");
        table.Start();
        var commands = writers.Select(w => Task.Run(() => w.RunAsync(device, timed, finish.Token))).ToArray();
        async Task CheckWritersAsync()
        {
            foreach (var command in commands)
                if (command.IsFaulted) await command;
        }
        async Task UntilAsync(Func<bool> condition)
        {
            long wait = Stopwatch.GetTimestamp();
            while (!condition())
            {
                await CheckWritersAsync();
                Assert.IsNull(table.Error);
                Assert.IsTrue(Stopwatch.GetElapsedTime(wait).TotalSeconds < 20,
                    $"等待超时 good={table.Good.Sum()} failed={table.Failed} recovered={table.Recovered} stopped={table.Stopped}");
                await Task.Delay(5);
            }
        }

        async Task InterruptAsync()
        {
            outages++;
            int target = outages * table.Points;
            long down = Stopwatch.GetTimestamp();
            device.Offline = true;
            await UntilAsync(() => table.Failed == target);
            if (timed) await Task.Delay(1500);
            long resume = Stopwatch.GetTimestamp();
            device.Offline = false;
            await UntilAsync(() => table.Recovered == target);
            Report(FormattableString.Invariant($"outage={outages} downMs={Stopwatch.GetElapsedTime(down, resume).TotalMilliseconds:F1} allGoodMs={Stopwatch.GetElapsedTime(resume).TotalMilliseconds:F1}"));
        }

        void Progress()
        {
            process.Refresh();
            Report(FormattableString.Invariant($"s={Stopwatch.GetElapsedTime(start).TotalSeconds:F1} good={string.Join("/", table.Good)} bad={table.Bad.Sum()} changes={table.Changes.Sum()} reads={device.Reads} writes={device.Writes.Sum()} sessions={device.Connections} active={device.Active} handles={process.HandleCount} threads={process.Threads.Count} heapMiB={GC.GetTotalMemory(false) / 1048576.0:F1} privateMiB={process.PrivateMemorySize64 / 1048576.0:F1}"));
        }

        try
        {
            await UntilAsync(() => table.Ready == table.Points && table.Good[2] >= 720 && writers.All(w => w.Confirmed > 0));
            Assert.AreEqual(0, table.Bad.Sum());
            start = Stopwatch.GetTimestamp();
            Progress();
            if (!timed) await InterruptAsync();
            else
            {
                int every = Math.Min(seconds, 150);
                int next = every / 2;
                int report = 60;
                long[] samples = table.Good.ToArray();
                int[] confirmed = writers.Select(w => w.Confirmed).ToArray();
                while (Stopwatch.GetElapsedTime(start).TotalSeconds < seconds)
                {
                    double elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
                    await CheckWritersAsync();
                    Assert.IsNull(table.Error);
                    Assert.AreEqual(outages * table.Points, table.Failed, "非计划质量下降");
                    if (elapsed >= next && seconds - elapsed >= 5)
                    {
                        await InterruptAsync();
                        next += every;
                    }
                    if (elapsed >= report)
                    {
                        Progress();
                        for (int i = 0; i < samples.Length; i++)
                        {
                            Assert.IsTrue(table.Good[i] > samples[i], $"周期 {i} 一分钟内未采到新样本");
                            samples[i] = table.Good[i];
                        }
                        for (int i = 0; i < confirmed.Length; i++)
                        {
                            Assert.IsTrue(writers[i].Confirmed > confirmed[i], $"写入任务 {i} 一分钟内没有成功读回");
                            confirmed[i] = writers[i].Confirmed;
                        }
                        report += 60;
                    }
                    await Task.Delay(100);
                }
            }
            // 确认恢复后写入和三个周期的采集都仍在推进。
            var before = writers.Select(w => w.Confirmed).ToArray();
            long slow = table.Good[2];
            await UntilAsync(() => table.Good[2] >= slow + 480 &&
                writers[0].Confirmed > before[0] && writers[1].Confirmed > before[1]);
            Progress();
            Assert.IsTrue(outages > 0);
            if (timed && seconds % 150 == 0) Assert.AreEqual(seconds / 150, outages);
            table.Drain(outages);
            await UntilAsync(() => table.Stopped == table.Points);
        }
        finally
        {
            device.Offline = false;
            finish.Cancel();
            try { await Task.WhenAll(commands).WaitAsync(TimeSpan.FromSeconds(15)); }
            finally { await table.StopAsync(); }
        }
        await UntilAsync(() => device.Active == 0);
        Assert.IsFalse(device.Connection.IsConnected());
        Assert.AreEqual(0, device.Connection.Groups.Count);
        Assert.AreEqual(0, device.Connection.Session.PendingOperations);
        Assert.AreEqual(0, device.Rejected);
        Assert.IsNull(table.Error);
        Assert.AreEqual(outages * table.Points, table.Failed);
        Assert.AreEqual(table.Failed, table.Recovered);
        Assert.IsTrue(device.Connections >= outages + 1);
        Assert.AreEqual(writers.Sum(w => w.Checks), device.ReadBacks);
        for (int i = 0; i < 2; i++)
        {
            Assert.AreEqual(writers[i].Confirmed, device.Writes[i], "设备执行次数与确认数不一致");
            Assert.IsTrue(writers[i].Checks - writers[i].Confirmed <= outages, "写入中断次数超出计划断线次数。");
            Report($"writer={i} {writers[i]}");
        }
        for (int i = 0; i < 3; i++)
            Report($"tier={i} good={table.Good[i]} bad={table.Bad[i]} changes={table.Changes[i]} periodMs={table.Periods[i]}");
        Report($"responseDelayMs={device.ResponseDelay} checks={device.ReadBacks} recovered={table.Recovered} active={device.Active}");
    }

    private sealed class Writer(int index)
    {
        private readonly Milliseconds wait = new(), write = new(), verified = new();
        private int confirmed;
        internal int Confirmed => Volatile.Read(ref confirmed);
        internal int Checks { get; private set; }

        internal async Task RunAsync(ModbusFieldDevice device, bool timed, CancellationToken finish)
        {
            var connection = device.Connection;
            using var command = new ModbusItem<ushort> { Addr = (ModbusFieldDevice.Command + index).ToString() };
            ushort last = 0;
            while (!finish.IsCancellationRequested)
            {
                ushort value = (ushort)(last % 60000 + 1);
                long started = Stopwatch.GetTimestamp();
                // 与 S7 基线相同，在会话可重入锁入口测量排队时间。写后读回独立排队。
                bool ok = connection.Session.Execute(() =>
                {
                    wait.Add(started);
                    return command.Write(connection, value);
                });
                long sent = Stopwatch.GetTimestamp();
                if (ok) Assert.AreEqual(PlcWriteReadback.Pending, command.GetState().WriteReadback);
                ushort actual;
                while (!command.TryRead(connection, out actual))
                {
                    if (Stopwatch.GetElapsedTime(sent).TotalSeconds > 12) Assert.Fail("写入后无法恢复读回。");
                    await Task.Delay(timed ? 100 : 10);
                }
                Checks++;
                // 此场景的断线发生在执行命令之前。写后丢应答由独立测试覆盖。
                Assert.AreEqual(ok ? value : last, actual);
                Assert.AreEqual(actual, command.Data);
                if (ok)
                {
                    var state = command.GetState();
                    Assert.AreEqual(PlcWriteReadback.Matched, state.WriteReadback);
                    Assert.AreEqual(value, state.LastWriteValue);
                    Assert.AreEqual(actual, state.ReadbackValue);
                    Assert.IsNotNull(state.ReadbackAt);
                    Assert.AreEqual(state.LastReadAt, state.ReadbackAt);
                    last = value;
                    write.Add(started, sent);
                    verified.Add(started);
                    Interlocked.Increment(ref confirmed);
                }
                await Task.Delay(timed ? (index == 0 ? 337 : 733) : 7);
            }
        }

        public override string ToString() =>
            $"confirmed={Confirmed} interrupted={Checks - Confirmed} waitMs={wait} writeMs={write} readBackMs={verified}";
    }
}
