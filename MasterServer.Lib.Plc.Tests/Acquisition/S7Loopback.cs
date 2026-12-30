using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using MasterServer.Lib.Plc.S7Net;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

/// <summary>仅应答本组测试的 DB1 读和一个 INT 回写。每台模拟设备只接受本机的单会话。</summary>
internal sealed class S7Loopback : IAsyncDisposable
{
    internal const int Command = 100;
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly Task server;
    private readonly Dictionary<int, short> words;
    private readonly int delayMs;
    private int reads;

    internal S7ConnectInfo Connection { get; }
    internal int Reads => Volatile.Read(ref reads);
    internal int LastReadItems { get; private set; }
    internal List<(long Start, double Milliseconds)> Delays { get; } = [];
    internal int Writes { get; private set; }
    internal int Confirmations { get; private set; }
    internal volatile bool Offline;
    internal bool DropWriteReply { get; init; }
    internal Func<int, short>? ReadWord { get; init; }
    internal volatile int BadAddress = -1;
    internal volatile Func<Task>? BeforeReply;
    private volatile TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task Closed => closed.Task;

    internal S7Loopback(int[] offsets, int delayMs = 0)
    {
        this.delayMs = delayMs;
        words = offsets.ToDictionary(i => i, ValueAt);
        words.Add(Command, 0);
        listener.Start();
        Connection = new S7ConnectInfo
        {
            Id = "local", Address = IPAddress.Loopback.ToString(),
            Port = ((IPEndPoint)listener.LocalEndpoint).Port, ReConnectSeconds = 0
        };
        server = ServeAsync(stop.Token);
    }

    // 同时覆盖合法零值、符号位和大端字节序。
    internal static short ValueAt(int offset) => offset == 0 ? (short)0 : (short)(-1000 - offset);

    private async Task ServeAsync(CancellationToken token)
    {
        while (true)
        {
            using var client = await LoopbackListener.AcceptAsync(listener, token);
            client.NoDelay = true;
            closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                var stream = client.GetStream();
                while (await ReceiveAsync(stream, token) is { } request)
                {
                    if (request[5] == 0xe0) // COTP 连接确认
                    {
                        request[5] = 0xd0;
                        await stream.WriteAsync(request, token);
                        continue;
                    }
                    if (request[17] == 0xf0) // 协商 240 字节 PDU
                    {
                        await stream.WriteAsync(Reply(request, [0xf0, 0, 0, 1, 0, 1, 0, 240], []), token);
                        continue;
                    }
                    if (Offline) break;
                    var response = Exchange(request);
                    if (DropWriteReply && request[17] == 5) break;
                    if (BeforeReply is { } pause) await pause().WaitAsync(token);
                    if (delayMs > 0)
                    {
                        long start = Stopwatch.GetTimestamp();
                        await Task.Delay(delayMs, token);
                        Delays.Add((start, Stopwatch.GetElapsedTime(start).TotalMilliseconds));
                    }
                    await stream.WriteAsync(response, token);
                }
            }
            finally { closed.TrySetResult(); }
        }
    }

    private static async Task<byte[]?> ReceiveAsync(NetworkStream stream, CancellationToken token)
    {
        var header = new byte[4];
        if (await stream.ReadAsync(header.AsMemory(0, 1), token) == 0) return null;
        await stream.ReadExactlyAsync(header.AsMemory(1), token);
        int length = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(2));
        if (length is < 7 or > 247) throw new InvalidDataException("TPKT 长度超出测试范围。");
        var packet = new byte[length];
        header.CopyTo(packet, 0);
        await stream.ReadExactlyAsync(packet.AsMemory(4), token);
        return packet;
    }

    private byte[] Exchange(byte[] request)
    {
        byte function = request[17], count = request[18];
        var data = new List<byte>();
        for (int i = 0; i < count; i++)
        {
            var item = request.AsSpan(19 + 12 * i, 12);
            int length = BinaryPrimitives.ReadUInt16BigEndian(item[4..]);
            int bits = (item[9] << 16) | (item[10] << 8) | item[11];
            int start = bits / 8;
            if (item[3] != 2 || item[6] != 0 || item[7] != 1 || item[8] != 0x84 ||
                bits % 16 != 0 || length is < 2 or > 222 || length % 2 != 0)
                throw new InvalidDataException("测试只允许按字访问 DB1。");

            if (function == 5 && start == Command && length == 2 && count == 1)
            {
                words[Command] = BinaryPrimitives.ReadInt16BigEndian(request.AsSpan(35));
                Writes++;
                data.Add(0xff);
                continue;
            }
            if (function != 4) throw new InvalidDataException("不支持该操作。");
            if (start == Command) Confirmations++;
            else if (i == 0)
            {
                LastReadItems = count;
                Interlocked.Increment(ref reads);
            }

            int bad = BadAddress;
            if (bad >= start && bad < start + length)
            {
                data.AddRange([0x05, 0, 0, 0]); // 地址越界
                continue;
            }
            data.AddRange([0xff, 4, (byte)(length >> 5), (byte)(length << 3)]);
            for (int p = start; p < start + length; p += 2)
            {
                short value = words[p]; // 未声明的空洞不能被连续读取。
                if (ReadWord != null && p != Command) value = ReadWord(p);
                data.Add((byte)(value >> 8));
                data.Add((byte)value);
            }
        }
        return Reply(request, [function, count], data);
    }

    private static byte[] Reply(byte[] request, byte[] parameters, List<byte> data)
    {
        int length = 19 + parameters.Length + data.Count;
        if (length > 247) throw new InvalidDataException("响应超过协商的 PDU。");
        return [3, 0, 0, (byte)length, 2, 0xf0, 0x80, 0x32, 3, 0, 0, request[11], request[12],
            0, (byte)parameters.Length, 0, (byte)data.Count, 0, 0, .. parameters, .. data];
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        try { await server; }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally
        {
            listener.Stop();
            Connection.Disconnect();
            stop.Dispose();
        }
    }
}
