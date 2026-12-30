using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reactive.Disposables;
using MasterServer.Lib.Plc.Mc;
using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.Modbus.Api;
using MasterServer.Lib.Plc.ModbusRtu;
using MasterServer.Lib.Plc.S7Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NModbus;
using NModbus.IO;
using NModbus.Utility;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

/// <summary>同一连接、500 个连续 Int16，每个值每轮都变。核对逐项订阅与读取次数。</summary>
[TestClass, DoNotParallelize, TestCategory("PlcScale")]
public class SubscriptionScaleTests
{
    private const int Points = 500;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);
    private sealed class Line : BasePlcConfig { }

    // 正负交替，既可辨认点号，也能发现相邻轮次重复或丢失的通知。
    private static short Value(int index, int round) => (short)((index + 1) * (round % 2 == 0 ? 1 : -1));

    [DataTestMethod]
    [DataRow(100, true, false)]
    [DataRow(50, true, false)]
    [DataRow(5, true, false)]
    [DataRow(1, true, false)]
    [DataRow(1, false, false)]
    [DataRow(100, true, true)]
    [DataRow(50, true, true)]
    [DataRow(500, true, true)]
    public async Task ModbusTcpKeepsTheSameTableAcrossGroupSizes(int groups, bool subscribe, bool grouped)
    {
        int rounds = int.Parse(Environment.GetEnvironmentVariable("PLC_SCALE_ROUNDS") ?? "3");
        Assert.IsTrue(rounds is >= 3 and <= 100);
        bool measure = rounds > 3;
        if (measure && groups == Points)
            await CompareModbusAsync(groups, subscribe, false, rounds);
        await CompareModbusAsync(groups, subscribe, grouped, rounds);
    }

    private static async Task CompareModbusAsync(int groups, bool subscribe, bool grouped, int rounds)
    {
        bool measure = rounds > 3;
        if (measure) Console.WriteLine($"AutoGroupPolling={grouped}");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var connection = new ModbusConnectInfo
        {
            Address = IPAddress.Loopback.ToString(), Port = ((IPEndPoint)listener.LocalEndpoint).Port, SlaveId = "1",
            AutoGroupPolling = grouped
        };
        using var cancel = new CancellationTokenSource();
        var factory = new ModbusFactory();
        using var network = factory.CreateSlaveNetwork(listener);
        var registers = new Registers(measure);
        network.AddSlave(factory.CreateSlave(1, registers));
        var server = network.ListenAsync(cancel.Token);

        // 同步轮询与回环端共用测试进程。给收发预留线程，避免把线程池扩容时间算作通信时间。
        ThreadPool.GetMinThreads(out int workers, out int io);
        try
        {
            // 不为自动分组提高线程池下限。单点旧路径仅在计时时提供足够的阻塞线程。
            int minimum = grouped ? workers : groups + 4;
            if (workers < minimum) ThreadPool.SetMinThreads(minimum, io);
            if (groups == Points)
                await ExerciseItems(connection, i => new ModbusItem<short> { Addr = i.ToString() }, rounds, measure);
            else
                await Exercise(connection, Enumerable.Range(0, groups)
                    .Select(i => new ModbusArray<short> { Addr = (i * Points / groups).ToString() }).ToArray(),
                    rounds, subscribe, measure);
            if (grouped)
            {
                // 冷启动时可能分两批加入，稳定后每轮 5 帧。
                Assert.IsTrue(registers.Requests >= 5 * rounds && registers.Requests <= 5 * rounds + 6,
                    $"分组后共读取 {registers.Requests} 次。");
            }
            else Assert.AreEqual(Math.Max(5, groups) * rounds, registers.Requests);
            if (measure) Console.WriteLine($"requests={registers.Requests} delayMs={S7BaselineTests.Quantiles(registers.Delays)}");
        }
        finally
        {
            ThreadPool.SetMinThreads(workers, io);
            // NModbus 取消监听时会关闭等待 Accept 的套接字。
            bool accepting = !server.IsCompleted;
            cancel.Cancel();
            try { await server.WaitAsync(Limit); }
            catch (OperationCanceledException) when (server.IsCanceled) { }
            catch (SocketException ex) when (accepting && ex.SocketErrorCode == SocketError.OperationAborted) { }
        }
    }

    private static async Task ExerciseItems(ConnectInfo connection, Func<int, DataItem<short>> create,
        int rounds, bool measure = false)
    {
        var line = new Line { Connection = [connection] };
        using var resources = new CompositeDisposable();
        var nodes = Enumerable.Range(0, Points).Select(create).ToArray();
        var times = new List<long>[Points];
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int remaining = Points;
        var samples = new int[Points];
        for (int i = 0; i < Points; i++)
        {
            int index = i;
            var node = nodes[i];
            var trace = times[i] = [];
            resources.Add(node);
            node.ParentConfig = line;
            resources.Add(node.Samples.Subscribe(sample =>
            {
                if (!sample.IsGood) finished.TrySetException(sample.Error);
                else if (sample.Value != Value(index, samples[index]++))
                    finished.TrySetException(new InvalidDataException($"点位 {index} 样本异常。"));
            }));
            resources.Add(node.DataChanged.Subscribe(value =>
            {
                if (value != Value(index, trace.Count))
                    finished.TrySetException(new InvalidDataException($"点位 {index} 通知异常。"));
                trace.Add(Stopwatch.GetTimestamp());
                if (trace.Count != rounds) return;
                node.StopPolling();
                if (Interlocked.Decrement(ref remaining) == 0) finished.TrySetResult();
            }));
        }
        long begin = Stopwatch.GetTimestamp();
        try
        {
            // 固定跨协议帧断言的首轮成员。Modbus TCP 的前后计时不持有此锁。
            void Start()
            {
                foreach (var node in nodes) node.StartPolling(TimeSpan.FromMilliseconds(measure ? 40 : 1));
            }
            if (connection is ModbusConnectInfo) Start();
            else lock (connection.Groups) Start();
            await finished.Task.WaitAsync(measure ? TimeSpan.FromSeconds(30 + rounds * 12) : TimeSpan.FromSeconds(30));
        }
        finally
        {
            await Task.WhenAll(nodes.Select(node => node.StopPollingAsync())).WaitAsync(Limit);
            await line.StopAsync();
        }
        Assert.IsTrue(samples.All(n => n == rounds));
        CollectionAssert.AreEqual(Enumerable.Range(0, Points).Select(i => Value(i, rounds - 1)).ToArray(),
            nodes.Select(n => n.Data).ToArray());
        if (measure) PrintIntervals(times, samples.Sum(), begin);
    }

    [DataTestMethod]
    [DataRow(false, 0, 5)]
    [DataRow(true, 0, 5)]
    [DataRow(true, 32, 32)] // 每段 32 字节，能容纳 16 个 INT。
    [DataRow(true, 101, 10)]
    [DataRow(true, 500, 5)]
    public async Task S7DeliversEveryChangeAcrossPduBoundaries(bool grouped, int limit, int frames)
    {
        int[] rounds = new int[Points];
        await using var device = new S7Loopback(Enumerable.Range(0, Points).Select(i => 256 + i * 2).ToArray())
        {
            ReadWord = offset =>
            {
                int i = (offset - 256) / 2;
                return Value(i, rounds[i]++);
            }
        };
        device.Connection.AutoGroupPolling = grouped;
        device.Connection.MaxPollingGroupLength = (ushort)limit;
        if (grouped)
            await ExerciseItems(device.Connection, i => new S7Item<short> { Addr = (256 + i * 2).ToString() }, 3);
        else await Exercise(device.Connection, [new S7Array<short> { Addr = "256" }], 3);
        Assert.AreEqual(3 * frames, device.Reads); // 101 字节只能容纳 50 个完整 INT。
    }

    [TestMethod]
    public async Task S7BitsCrossAByteBoundaryAndKeepDbAndAreaSeparate()
    {
        await using var device = new S7Loopback([256]) { ReadWord = _ => unchecked((short)0x8001) };
        device.Connection.AutoGroupPolling = true;
        var line = new Line { Connection = [device.Connection] };
        using var a = new S7Item<bool> { ParentConfig = line, Addr = "256", BitAdr = 7 };
        using var b = new S7Item<bool> { ParentConfig = line, Addr = "257", BitAdr = 0 };
        using var other = new S7Item<bool> { ParentConfig = line, Addr = "257", DB = 2 };
        Assert.AreNotEqual(a.CreatePollRange().Key, other.CreatePollRange().Key);
        other.DB = 1;
        other.DataType = S7.Net.DataType.Memory;
        Assert.AreNotEqual(a.CreatePollRange().Key, other.CreatePollRange().Key);
        await CheckPairAsync(device.Connection, a, b, true, true);
        Assert.AreEqual(1, device.Reads);
        device.Connection.MaxPollingGroupLength = 1;
        Assert.AreEqual(1, a.CreatePollRange().Limit);
        Assert.AreEqual(8, b.CreatePollRange().Limit);
    }

    [TestMethod]
    public async Task McBinaryMCoilsUseBitUnits()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var connection = new McConnectInfo
        {
            Address = IPAddress.Loopback.ToString(), Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            AutoGroupPolling = true
        };
        var line = new Line { Connection = [connection] };
        using var a = new McItem<bool> { ParentConfig = line, Addr = "M13", Data = true };
        using var b = new McItem<bool> { ParentConfig = line, Addr = "M14" };
        using var timeout = new CancellationTokenSource(Limit);
        async Task Serve()
        {
            using var client = await listener.AcceptTcpClientAsync(timeout.Token);
            await McCompatibilityTests.Exchange(client.GetStream(), timeout.Token, 0x50,
                [1, 4, 1, 0, 13, 0, 0, 0x90, 2, 0], [0x01]);
        }
        try { await Task.WhenAll(Serve(), CheckPairAsync(connection, a, b, false, true)); }
        finally { connection.Disconnect(); }
    }

    private static async Task CheckPairAsync(ConnectInfo connection, DataItem<bool> a, DataItem<bool> b,
        bool expectedA, bool expectedB)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var observer = b.Samples.Subscribe(sample =>
        {
            if (!sample.IsGood) done.TrySetException(sample.Error);
        });
        using var changed = b.DataChanged.Subscribe(_ => done.TrySetResult());
        lock (connection.Groups)
        {
            b.StartPolling(TimeSpan.FromMinutes(1));
            a.StartPolling(TimeSpan.FromMinutes(1));
        }
        try { await done.Task.WaitAsync(Limit); }
        finally { await Task.WhenAll(a.StopPollingAsync(), b.StopPollingAsync()).WaitAsync(Limit); }
        Assert.AreEqual(expectedA, a.Data);
        Assert.AreEqual(expectedB, b.Data);
    }

    [DataTestMethod]
    [DataRow(false, 0)]
    [DataRow(true, 0)]
    [DataRow(true, 32)]
    [DataRow(true, 128)]
    public async Task McBinary3EDeliversEveryWordWithinLimit(bool grouped, int limit)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var connection = new McConnectInfo
        {
            Address = IPAddress.Loopback.ToString(), Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            AutoGroupPolling = grouped, MaxPollingGroupLength = (ushort)limit
        };
        using var timeout = new CancellationTokenSource(Limit);
        async Task Serve()
        {
            using var client = await listener.AcceptTcpClientAsync(timeout.Token);
            int batch = limit == 0 ? Points : limit;
            for (int round = 0; round < 3; round++)
            for (int start = 0; start < Points; start += batch)
            {
                int count = Math.Min(batch, Points - start);
                var data = new byte[count * 2];
                for (int i = 0; i < count; i++)
                    BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i * 2), Value(start + i, round));
                await McCompatibilityTests.Exchange(client.GetStream(), timeout.Token, 0x50,
                    [1, 4, 0, 0, (byte)start, (byte)(start >> 8), 0, 0xa8, (byte)count, (byte)(count >> 8)], data);
            }
        }
        await Task.WhenAll(Serve(), grouped
            ? ExerciseItems(connection, i => new McItem<short> { Addr = $"D{i}" }, 3)
            : Exercise(connection, [new McArray<short> { Addr = "D0" }], 3));
    }

    [DataTestMethod]
    [DataRow(false, 0, 5)]
    [DataRow(true, 0, 5)]
    [DataRow(true, 32, 16)]
    [DataRow(true, 125, 5)]
    public async Task ModbusRtuDeliversChangesAndAccountsForSerialBytes(bool grouped, int limit, int frames)
    {
        using var wire = new RtuStream();
        using var master = new ModbusFactory().CreateRtuMaster(wire);
        master.Transport.Retries = 0;
        var connection = new MemoryRtu { SlaveId = "1", Master = master, AutoGroupPolling = grouped };
        connection.MaxPollingGroupLength = (ushort)limit;
        if (grouped)
            await ExerciseItems(connection, i => new ModbusItem<short> { Addr = i.ToString() }, 3);
        else await Exercise(connection, [new ModbusArray<short> { Addr = "0" }], 3);
        Assert.AreEqual(3 * (frames * (8 + 5) + Points * 2), wire.TotalBytes);
    }

    private static async Task Exercise(ConnectInfo connection, ArrayNode<short>[] nodes, int rounds,
        bool subscribe = true, bool measure = false)
    {
        var line = new Line { Connection = [connection] };
        using var resources = new CompositeDisposable();
        int size = Points / nodes.Length;
        int[] changes = new int[Points];
        var times = new List<long>[nodes.Length];
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int remaining = nodes.Length;
        for (int n = 0; n < nodes.Length; n++)
        {
            var node = nodes[n];
            resources.Add(node);
            node.ParentConfig = line;
            node.DataItems = Enumerable.Range(0, size).Select(_ => new DataItem<short>()).ToList();
            node.InitializeDataItems();
            int start = n * size;
            var trace = times[n] = [];
            for (int j = 0; subscribe && j < size; j++)
            {
                int index = start + j;
                resources.Add(node.DataItems[j].DataChanged.Subscribe(value =>
                {
                    if (value != Value(index, changes[index]++))
                        finished.TrySetException(new InvalidDataException($"点位 {index} 的值或通知顺序异常。"));
                }));
            }
            resources.Add(node.Samples.Subscribe(sample =>
            {
                if (!sample.IsGood) finished.TrySetException(sample.Error);
            }));
            // 数组变化在子项缓存及变化通知之后发布，从此处测量订阅端的实际刷新。
            resources.Add(node.DataChanged.Subscribe(change =>
            {
                trace.Add(Stopwatch.GetTimestamp());
                if (change.ChangeCount != size)
                    finished.TrySetException(new InvalidDataException("数组变化项数不符。"));
                if (trace.Count != rounds) return;
                node.StopPolling();
                if (Interlocked.Decrement(ref remaining) == 0) finished.TrySetResult();
            }));
        }
        long begin = Stopwatch.GetTimestamp();
        try
        {
            foreach (var node in nodes) node.StartPolling(TimeSpan.FromMilliseconds(measure ? 40 : 1));
            await finished.Task.WaitAsync(measure ? TimeSpan.FromSeconds(15 + rounds * 4) : Limit);
        }
        finally
        {
            await Task.WhenAll(nodes.Select(node => node.StopPollingAsync())).WaitAsync(Limit);
            await line.StopAsync();
        }
        Assert.IsTrue(changes.All(count => count == (subscribe ? rounds : 0)));
        var cache = nodes.SelectMany(node => node.DataItems).Select(p => p.Data).ToArray();
        CollectionAssert.AreEqual(Enumerable.Range(0, Points).Select(i => Value(i, rounds - 1)).ToArray(), cache);
        if (measure) PrintIntervals(times, changes.Sum(), begin);
    }

    private static void PrintIntervals(List<long>[] times, int callbacks, long begin)
    {
        double elapsed = Stopwatch.GetElapsedTime(begin, times.Max(t => t[^1])).TotalMilliseconds;
        var intervals = times.SelectMany(t => t.Zip(t.Skip(1), (a, b) => Stopwatch.GetElapsedTime(a, b).TotalMilliseconds)).ToArray();
        Console.WriteLine(FormattableString.Invariant(
            $"groups={times.Length} callbacks={callbacks} elapsedMs={elapsed:F2} periodMs={S7BaselineTests.Quantiles(intervals)} maxMs={intervals.Max():F2} <=250ms={intervals.Count(t => t <= 250) * 100.0 / intervals.Length:F1}%"));
    }

    // NModbus TCP 主站、从站均使用现有 SDK。只响应保持寄存器读取。
    private sealed class Registers(bool measure) : ISlaveDataStore, IPointSource<ushort>
    {
        private readonly int[] rounds = new int[Points];
        internal int Requests { get; private set; }
        internal List<double> Delays { get; } = [];
        public IPointSource<ushort> HoldingRegisters => this;
        public IPointSource<ushort> InputRegisters => throw new NotSupportedException();
        public IPointSource<bool> CoilDiscretes => throw new NotSupportedException();
        public IPointSource<bool> CoilInputs => throw new NotSupportedException();
        public void WritePoints(ushort address, ushort[] points) => throw new NotSupportedException();

        public ushort[] ReadPoints(ushort address, ushort count)
        {
            Requests++;
            if (measure)
            {
                long start = Stopwatch.GetTimestamp();
                Thread.Sleep(5);
                Delays.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
            return Enumerable.Range(address, count).Select(i => unchecked((ushort)Value(i, rounds[i]++))).ToArray();
        }
    }

    [UseModbusConnector(typeof(MemoryConnector))]
    internal sealed class MemoryRtu : ModbusRtuConnectInfo
    {
        public required IModbusMaster Master { get; init; }
    }

    private sealed class MemoryConnector : IModbusConnector
    {
        public static MemoryConnector Instance { get; } = new();
        public bool Connected(BaseModbusConnectInfo conn) => true;
        public IModbusMaster Connect(BaseModbusConnectInfo conn) => ((MemoryRtu)conn).Master;
    }

    // 保留 NModbus 的 RTU 帧收发和校验，仅替代物理串口。这里不模拟波特率。
    internal sealed class RtuStream : IStreamResource
    {
        internal bool Offline { get; set; }
        private ushort? command;
        private readonly Registers registers = new(false);
        private byte[] response = [];
        private int position;
        public int TotalBytes { get; private set; }
        public int InfiniteTimeout => Timeout.Infinite;
        public int ReadTimeout { get; set; }
        public int WriteTimeout { get; set; }
        public void Dispose() { }
        public void DiscardInBuffer() => response = [];

        public void Write(byte[] buffer, int offset, int count)
        {
            var frame = buffer.AsSpan(offset, count);
            if (Offline) throw new TimeoutException();
            if (count == 11 && frame[..7].SequenceEqual(new byte[] { 1, 16, 0, 0, 0, 1, 2 }) &&
                frame[9..].SequenceEqual(ModbusUtility.CalculateCrc(frame[..9].ToArray())))
            {
                command = BinaryPrimitives.ReadUInt16BigEndian(frame[7..]);
                response = [.. frame[..6], .. ModbusUtility.CalculateCrc(frame[..6].ToArray())];
                position = 0;
                TotalBytes += count;
                return;
            }
            if (count != 8 || frame[0] != 1 || frame[1] != 3 ||
                !frame[6..].SequenceEqual(ModbusUtility.CalculateCrc(frame[..6].ToArray())))
                throw new InvalidDataException("预期站号 1 的 RTU 保持寄存器请求。");
            ushort[] words = command.HasValue ? [command.Value] : registers.ReadPoints(BinaryPrimitives.ReadUInt16BigEndian(frame[2..]),
                BinaryPrimitives.ReadUInt16BigEndian(frame[4..]));
            var payload = new byte[3 + 2 * words.Length];
            payload[0] = 1;
            payload[1] = 3;
            payload[2] = checked((byte)(words.Length * 2));
            for (int i = 0; i < words.Length; i++)
                BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(3 + i * 2), words[i]);
            response = [.. payload, .. ModbusUtility.CalculateCrc(payload)];
            position = 0;
            TotalBytes += count;
        }

        public int Read(byte[] buffer, int offset, int count)
        {
            int length = Math.Min(count, response.Length - position);
            if (length <= 0) throw new EndOfStreamException();
            Array.Copy(response, position, buffer, offset, length);
            TotalBytes += length;
            position += length;
            return length;
        }
    }
}
