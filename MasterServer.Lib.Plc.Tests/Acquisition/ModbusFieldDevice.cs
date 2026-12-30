using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.Modbus.Api;
using NModbus;
using NModbus.Data;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

// 仅监听本机临时端口。用 SDK 从站处理功能码，测试端控制 TCP 帧的应答时间、丢应答和断线时机。
internal sealed class ModbusFieldDevice : IAsyncDisposable
{
    internal const ushort Command = 4000;
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly Task server;
    private readonly ModbusFactory factory = new();
    private readonly IModbusSlave slave;
    private readonly Random jitter = new(240);
    private readonly Dictionary<(byte Function, int Start, int Count), Action> segments = [];
    private int active;

    internal readonly int[] Writes = new int[2];
    internal readonly Milliseconds ResponseDelay = new();
    internal ModbusConnectInfo Connection { get; }
    internal ISlaveDataStore Store => slave.DataStore;
    internal int Reads { get; private set; }
    internal int ReadBacks { get; private set; }
    internal int Connections { get; private set; }
    internal int Active => Volatile.Read(ref active);
    internal int SegmentCount => segments.Count;
    internal volatile bool Offline;
    internal bool LoseWriteReply { get; init; }
    internal int SilentRead { get; init; }
    internal bool SimulateDelay { get; init; }
    internal ushort RegisterLimit { get; init; } = 100;
    internal int Rejected { get; private set; }

    internal ModbusFieldDevice(bool timed = false)
    {
        slave = factory.CreateSlave(1, new DefaultSlaveDataStore());
        listener.Start();
        Connection = new ModbusConnectInfo
        {
            Address = IPAddress.Loopback.ToString(), Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            SlaveId = "1", AutoGroupPolling = true, Endian = ModbusEndian.BigEndian,
            TimeOut = 2000, ReConnectSeconds = timed ? 0.25 : 0.05
        };
        server = ServeAsync(stop.Token);
    }

    internal void Map(bool coil, int start, int count, Action update) =>
        segments.Add(((byte)(coil ? 1 : 3), start, count), update);

    private async Task ServeAsync(CancellationToken token)
    {
        while (true)
        {
            using var client = await LoopbackListener.AcceptAsync(listener, token);
            client.NoDelay = true;
            Connections++;
            Interlocked.Increment(ref active);
            try
            {
                var stream = client.GetStream();
                byte[] header = new byte[6];
                while (await stream.ReadAsync(header.AsMemory(0, 1), token) != 0)
                {
                    await stream.ReadExactlyAsync(header.AsMemory(1), token);
                    int size = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(4));
                    if (size is < 6 or > 254 || header[2] != 0 || header[3] != 0)
                        throw new InvalidDataException("Modbus TCP 头部无效。");
                    byte[] request = new byte[size];
                    await stream.ReadExactlyAsync(request, token);
                    if (Offline) break; // 收到请求后关闭 TCP，恢复前也拒绝新会话的请求。
                    var response = Respond(request);
                    if (LoseWriteReply && request[1] == 16) break;
                    if (SilentRead > 0 && Reads == SilentRead && request[1] == 3) continue;
                    if (SimulateDelay)
                    {
                        long begin = Stopwatch.GetTimestamp();
                        int delay = jitter.Next(100) == 0 ? 65 : jitter.Next(2, 9);
                        await Task.Delay(delay, token);
                        ResponseDelay.Add(begin);
                    }
                    var packet = new byte[6 + response.Length];
                    header.CopyTo(packet, 0);
                    BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(4), checked((ushort)response.Length));
                    response.CopyTo(packet, 6);
                    await stream.WriteAsync(packet, token);
                }
            }
            finally { Interlocked.Decrement(ref active); }
        }
    }

    private byte[] Respond(byte[] frame)
    {
        var function = frame[1];
        int start = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(2));
        int count = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(4));
        if (frame[0] != slave.UnitId) throw new InvalidDataException("站号不符。");
        if (function == 3 && count > RegisterLimit)
        {
            Rejected++;
            return [slave.UnitId, 0x83, SlaveExceptionCodes.IllegalDataValue];
        }
        if (start is Command or Command + 1 && count == 1 && function is 3 or 16)
        {
            if (function == 16) Writes[start - Command]++;
            else ReadBacks++;
        }
        else if (segments.TryGetValue((function, start, count), out var update))
        {
            update();
            Reads++;
        }
        else throw new InvalidDataException($"读取跨越空洞或命令范围异常，功能码 {function}，地址 {start}，数量 {count}。");

        var message = factory.GetFunctionService(function).CreateRequest(frame);
        return slave.ApplyRequest(message).MessageFrame;
    }

    public async ValueTask DisposeAsync()
    {
        Connection.Disconnect();
        stop.Cancel();
        try { await server.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally
        {
            listener.Stop();
            stop.Dispose();
        }
    }
}

// 固定容量直方图，24 小时压测也不保留逐点时间序列。末桶包含所有超限值。
internal sealed class Milliseconds
{
    private readonly long[] bins = new long[10001];
    internal long Count { get; private set; }
    internal double Maximum { get; private set; }

    // 每个直方图只有一个写入方。停止后统计分位数。
    internal void Add(long start, long end = 0)
    {
        double value = Stopwatch.GetElapsedTime(start, end == 0 ? Stopwatch.GetTimestamp() : end).TotalMilliseconds;
        bins[(int)Math.Min(Math.Ceiling(value), bins.Length - 1)]++;
        Maximum = Math.Max(Maximum, value);
        Count++;
    }

    public override string ToString()
    {
        int At(int percentile)
        {
            long total = 0;
            for (int i = 0; i < bins.Length; i++)
                if ((total += bins[i]) * 100 >= Count * percentile) return i;
            return bins.Length - 1;
        }
        return FormattableString.Invariant($"n={Count} p50/95/99={At(50)}/{At(95)}/{At(99)} max={Maximum:F2}");
    }
}
