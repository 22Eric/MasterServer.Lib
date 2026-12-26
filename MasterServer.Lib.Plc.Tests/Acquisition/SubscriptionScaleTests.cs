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

/// <summary>同一连接、500 个连续 Int16，每个值每轮都变。只轮询数组，逐项检查通知。</summary>
[TestClass, DoNotParallelize, TestCategory("PlcScale")]
public class SubscriptionScaleTests
{
    private const int Points = 500;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);
    private sealed class Line : BasePlcConfig { }

    // 正负交替，既可辨认点号，也能发现相邻轮次重复或丢失的通知。
    private static short Value(int index, int round) => (short)((index + 1) * (round % 2 == 0 ? 1 : -1));

    [DataTestMethod]
    [DataRow(100, true)]
    [DataRow(50, true)]
    [DataRow(5, true)]
    [DataRow(1, true)]
    [DataRow(1, false)]
    public async Task ModbusTcpKeepsTheSameTableAcrossGroupSizes(int groups, bool subscribe)
    {
        int rounds = int.Parse(Environment.GetEnvironmentVariable("PLC_SCALE_ROUNDS") ?? "3");
        Assert.IsTrue(rounds is >= 3 and <= 100);
        bool measure = rounds > 3;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var connection = new ModbusConnectInfo
        {
            Address = IPAddress.Loopback.ToString(), Port = ((IPEndPoint)listener.LocalEndpoint).Port, SlaveId = "1"
        };
        using var cancel = new CancellationTokenSource();
        var factory = new ModbusFactory();
        using var network = factory.CreateSlaveNetwork(listener);
        var registers = new Registers(measure);
        network.AddSlave(factory.CreateSlave(1, registers));
        var server = network.ListenAsync(cancel.Token);
        var nodes = Enumerable.Range(0, groups)
            .Select(i => new ModbusArray<short> { Addr = (i * Points / groups).ToString() }).ToArray();

        // 同步轮询与回环端共用测试进程。给收发预留线程，避免把线程池扩容时间算作通信时间。
        ThreadPool.GetMinThreads(out int workers, out int io);
        try
        {
            if (workers < groups + 4) ThreadPool.SetMinThreads(groups + 4, io);
            await Exercise(connection, nodes, rounds, subscribe, measure);
            Assert.AreEqual(Math.Max(5, groups) * rounds, registers.Requests);
            if (measure) Console.WriteLine($"requests={registers.Requests} delayMs={S7BaselineTests.Quantiles(registers.Delays)}");
        }
        finally
        {
            if (workers < groups + 4) ThreadPool.SetMinThreads(workers, io);
            // NModbus 取消监听时会关闭等待 Accept 的套接字。
            bool accepting = !server.IsCompleted;
            cancel.Cancel();
            try { await server.WaitAsync(Limit); }
            catch (OperationCanceledException) when (server.IsCanceled) { }
            catch (SocketException ex) when (accepting && ex.SocketErrorCode == SocketError.OperationAborted) { }
        }
    }

    [TestMethod]
    public async Task S7DeliversEveryChangeAcrossPduBoundaries()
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
        await Exercise(device.Connection, [new S7Array<short> { Addr = "256" }], 3);
        Assert.AreEqual(3 * 5, device.Reads); // 1000 字节，每帧最多 222 字节。
    }

    [TestMethod]
    public async Task McBinary3EDeliversEveryWordFromOneBatch()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var connection = new McConnectInfo
        {
            Address = IPAddress.Loopback.ToString(), Port = ((IPEndPoint)listener.LocalEndpoint).Port
        };
        using var timeout = new CancellationTokenSource(Limit);
        async Task Serve()
        {
            using var client = await listener.AcceptTcpClientAsync(timeout.Token);
            for (int round = 0; round < 3; round++)
            {
                var data = new byte[Points * 2];
                for (int i = 0; i < Points; i++)
                    BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i * 2), Value(i, round));
                await McCompatibilityTests.Exchange(client.GetStream(), timeout.Token, 0x50,
                    [1, 4, 0, 0, 0, 0, 0, 0xa8, 0xf4, 1], data);
            }
        }
        await Task.WhenAll(Serve(), Exercise(connection, [new McArray<short> { Addr = "D0" }], 3));
    }

    [TestMethod]
    public async Task ModbusRtuDeliversChangesAndAccountsForSerialBytes()
    {
        using var wire = new RtuStream();
        using var master = new ModbusFactory().CreateRtuMaster(wire);
        master.Transport.Retries = 0;
        var connection = new MemoryRtu { SlaveId = "1", Master = master };
        await Exercise(connection, [new ModbusArray<short> { Addr = "0" }], 3);
        Assert.AreEqual(3 * 5 * (8 + 205), wire.TotalBytes);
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
        if (!measure) return;
        double elapsed = Stopwatch.GetElapsedTime(begin, times.Max(t => t[^1])).TotalMilliseconds;
        var intervals = times.SelectMany(t => t.Zip(t.Skip(1), (a, b) => Stopwatch.GetElapsedTime(a, b).TotalMilliseconds)).ToArray();
        Console.WriteLine(FormattableString.Invariant(
            $"groups={nodes.Length} callbacks={changes.Sum()} elapsedMs={elapsed:F2} periodMs={S7BaselineTests.Quantiles(intervals)} maxMs={intervals.Max():F2} <=250ms={intervals.Count(t => t <= 250) * 100.0 / intervals.Length:F1}%"));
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
    private sealed class MemoryRtu : ModbusRtuConnectInfo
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
    private sealed class RtuStream : IStreamResource
    {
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
            if (count != 8 || frame[0] != 1 || frame[1] != 3 ||
                !frame[6..].SequenceEqual(ModbusUtility.CalculateCrc(frame[..6].ToArray())))
                throw new InvalidDataException("预期站号 1 的 RTU 保持寄存器请求。");
            var words = registers.ReadPoints(BinaryPrimitives.ReadUInt16BigEndian(frame[2..]),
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
