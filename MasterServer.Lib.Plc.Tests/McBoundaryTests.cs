using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MasterServer.Lib.Plc.Mc;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests;

[TestClass]
public class McBoundaryTests
{
    private static McConnectInfo Connection(TcpListener listener, string frame)
    {
        listener.Start();
        return new McConnectInfo
        {
            Address = IPAddress.Loopback.ToString(), Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            RequestFrame = frame, TimeOut = 1500, ReConnectSeconds = 0
        };
    }

    [DataTestMethod]
    [DataRow("3E")]
    [DataRow("4E")]
    public async Task StringsStayInsideReservedWords(string frame)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        var connection = Connection(listener, frame);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        using var item = new McItem<string> { Addr = "D230", Length = 1, Data = "X" };
        foreach (var invalid in new[] { "abc", "😀", "日本", "a\0" })
        {
            Assert.IsFalse(item.Write(connection, invalid));
            Assert.AreEqual("X", item.Data);
            Assert.IsFalse(listener.Pending());
        }

        try
        {
            McConnector.Instance.EnsureConnected(connection);
            using var peer = await listener.AcceptTcpClientAsync(token);
            var stream = peer.GetStream();
            var encoding = CodePagesEncodingProvider.Instance.GetEncoding(932)!;
            int subheader = frame == "3E" ? 0x50 : 0x54;
            foreach (ushort words in new ushort[] { 1, 2, 4 })
            {
                item.Length = words;
                var memory = Enumerable.Repeat((byte)0x5a, words * 2 + 2).ToArray();
                var full = words == 1 ? "AB" : words == 2 ? "XYZZ" : "12345678";
                foreach (var value in new[] { full, "X", "日", "" })
                {
                    var write = Task.Run(() => item.Write(connection, value));
                    byte[] header = new byte[subheader == 0x50 ? 9 : 13];
                    await stream.ReadExactlyAsync(header, token);
                    Assert.AreEqual(subheader, (int)header[0]);
                    byte[] body = new byte[BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(header.Length - 2))];
                    await stream.ReadExactlyAsync(body, token);
                    CollectionAssert.AreEqual(new byte[] { 1, 0x14, 0, 0, 230, 0, 0, 0xa8 }, body[2..10]);
                    int count = BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(10));
                    Assert.AreEqual(12 + count * 2, body.Length);
                    body[12..].CopyTo(memory, 0);
                    Assert.AreEqual(words, (ushort)count);
                    CollectionAssert.AreEqual(new byte[] { 0x5a, 0x5a }, memory[^2..]);
                    byte[] expected = new byte[words * 2];
                    encoding.GetBytes(value).CopyTo(expected, 0);
                    CollectionAssert.AreEqual(expected, memory[..^2]);
                    header[0] |= 0x80;
                    BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(header.Length - 2), 2);
                    await stream.WriteAsync(header.Concat(new byte[2]).ToArray(), token);
                    Assert.IsTrue(await write.WaitAsync(token));
                    Assert.AreEqual(value, item.Data);
                    Assert.AreEqual(PlcWriteReadback.Pending, item.GetState().WriteReadback);

                    var read = Task.Run(() => item.ReadResult(connection));
                    await McCompatibilityTests.Exchange(stream, token, subheader,
                        [1, 4, 0, 0, 230, 0, 0, 0xa8, (byte)words, 0], memory[..^2]);
                    Assert.AreEqual(value, (await read.WaitAsync(token)).Value);
                    Assert.AreEqual(PlcWriteReadback.Matched, item.GetState().WriteReadback);
                }
            }
        }
        finally { connection.Disconnect(); }
    }

    [DataTestMethod]
    [DataRow("3E", true)]
    [DataRow("3E", false)]
    [DataRow("4E", true)]
    [DataRow("4E", false)]
    public async Task InvalidRangeNeverConnects(string frame, bool grouped)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        var connection = Connection(listener, frame);
        connection.AutoGroupPolling = grouped;
        using var item = new McItem<short> { Addr = "D16777216", Data = 12 };
        using var array = new McArray<short> { Addr = "D16777215", DataItems = [new() { Data = 13 }, new()] };
        var line = new ConfigLoadingTests.Line { Connection = [connection], Speed = item, Counts = array };
        line.InitializeArrayNodes();
        CollectionAssert.AreEquivalent(new[] { "Speed.Addr", "Counts.Addr" },
            line.Validate().Select(e => e.Path).ToArray());
        Assert.AreEqual(PlcReadFailure.Configuration, item.ReadResult(connection).Failure);
        Assert.AreEqual(PlcReadFailure.Configuration, array.ReadResult().Failure);
        Assert.IsFalse(item.TryRead(out _));
        Assert.IsFalse(array.TryRead(out _));
        Assert.IsFalse(item.Write(connection, 9));
        Assert.IsFalse(array.Write(connection, [8, 7]));
        Assert.IsFalse(array.Write(connection, [8]));
        using var bits = new McArray<bool> { Addr = "M16777215", DataItems = [new(), new()] };
        bits.InitializeDataItems();
        Assert.AreEqual(PlcReadFailure.Configuration, bits.ReadResult(connection).Failure);
        Assert.IsFalse(bits.Write(connection, [true, false]));
        using var bit = new McItem<bool> { Addr = "M16777216" };
        Assert.AreEqual(PlcReadFailure.Configuration, bit.ReadResult(connection).Failure);
        Assert.IsFalse(bit.Write(connection, true));
        using var wide = new McItem<double> { Addr = "D16777213" };
        using var text = new McItem<string> { Addr = "D16777215", Length = 2 };
        Assert.AreEqual(PlcReadFailure.Configuration, wide.ReadResult(connection).Failure);
        Assert.AreEqual(PlcReadFailure.Configuration, text.ReadResult(connection).Failure);
        Assert.IsFalse(wide.Write(connection, 1.0));
        Assert.IsFalse(text.Write(connection, "a"));
        var single = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var batch = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var one = item.Samples.Subscribe(s => single.TrySetResult(s.IsGood));
        using var many = array.Samples.Subscribe(s => batch.TrySetResult(s.IsGood));
        try
        {
            item.StartPolling(TimeSpan.FromMinutes(1));
            array.StartPolling(TimeSpan.FromMinutes(1));
            var quality = await Task.WhenAll(single.Task, batch.Task).WaitAsync(TimeSpan.FromSeconds(5));
            CollectionAssert.AreEqual(new[] { false, false }, quality);
            Assert.AreEqual((short)12, item.Data);
            Assert.AreEqual((short)13, array.DataItems[0].Data);
            Assert.IsFalse(listener.Pending());
        }
        finally { await line.StopAsync(); }
    }

    [DataTestMethod]
    [DataRow("3E", 0x50)]
    [DataRow("4E", 0x54)]
    public async Task LastWordCanStillBeReadIndependently(string frame, int subheader)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        var connection = Connection(listener, frame);
        connection.AutoGroupPolling = true;
        connection.MaxPollingGroupLength = 1;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var array = new McArray<short> { Addr = "D16777214", DataItems = [new(), new()],
            ParentConfig = new ConfigLoadingTests.Line { Connection = [connection] } };
        array.InitializeDataItems();
        var done = new TaskCompletionSource<short[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var sample = array.Samples.Subscribe(s => done.TrySetResult(s.Value));
        try
        {
            array.StartPolling(TimeSpan.FromMinutes(1));
            using var peer = await listener.AcceptTcpClientAsync(timeout.Token);
            await McCompatibilityTests.Exchange(peer.GetStream(), timeout.Token, subheader,
                [1, 4, 0, 0, 254, 255, 255, 0xa8, 2, 0], [1, 0, 2, 0]);
            CollectionAssert.AreEqual(new short[] { 1, 2 }, await done.Task.WaitAsync(timeout.Token));
        }
        finally { await array.StopPollingAsync(); connection.Disconnect(); }
    }
}
