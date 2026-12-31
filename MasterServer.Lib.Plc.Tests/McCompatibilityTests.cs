using System.Buffers.Binary;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using MasterServer.Lib.Plc.Mc;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests;

[TestClass]
public class McCompatibilityTests
{
    [DataTestMethod]
    [DataRow(null, "E3")]
    [DataRow(" ", "E3")]
    [DataRow("3e", "E3")]
    [DataRow(" e3 ", "E3")]
    [DataRow(" E4 ", "E4")]
    [DataRow("4e", "E4")]
    public void FrameNamesPreserveLegacyMapping(string? input, string expected)
    {
        var info = new McConnectInfo { RequestFrame = input };
        Assert.AreEqual(expected, info.GetRequestFrameName());
        McpXLib.Enums.RequestFrame legacy = info.ResolveRequestFrame();
        Assert.AreEqual(expected, legacy.ToString());
        Assert.AreEqual(input, info.RequestFrame);
    }

    [TestMethod]
    public void InvalidFrameFailsBeforeConnecting()
    {
        var info = new McConnectInfo { RequestFrame = "5E" };
        Assert.ThrowsException<NotSupportedException>(() => info.GetRequestFrameName());
        Assert.ThrowsException<NotSupportedException>(() => info.ResolveRequestFrame());
        Assert.ThrowsException<NotSupportedException>(() => McConnector.Instance.EnsureConnected(info));
        Assert.IsFalse(info.IsConnected());
    }

    [TestMethod]
    public void OnlyLegacyMethodsReturnSdkTypes()
    {
        var sdk = typeof(McpXLib.McpX).Assembly;
        var methods = typeof(McConnector).Assembly.GetExportedTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance |
                                          BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => m.ReturnType.Assembly == sdk || m.GetParameters().Any(p => p.ParameterType.Assembly == sdk))
            .ToArray();
        CollectionAssert.AreEquivalent(new[] { "McConnector.Connect", "McConnectInfo.ResolveRequestFrame" },
            methods.Select(m => $"{m.DeclaringType!.Name}.{m.Name}").ToArray());
        foreach (var method in methods)
            Assert.AreEqual(EditorBrowsableState.Never, method.GetCustomAttribute<EditorBrowsableAttribute>()?.State);
    }

    [DataTestMethod]
    [DataRow("3E", 0x50)]
    [DataRow("4E", 0x54)]
    public async Task BinaryTcpOperationsReuseSessionAndDisconnect(string frame, int subheader)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        var info = new McConnectInfo
        {
            Address = IPAddress.Loopback.ToString(), Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            RequestFrame = frame, TimeOut = 3000
        };
        var connector = McConnector.Instance;
        using var item = new McItem<short> { Addr = "D200" };
        using var array = new McArray<short> { Addr = "D210", DataItems = new() { new(), new() } };
        array.InitializeDataItems();
        try
        {
            connector.EnsureConnected(info);
            McpXLib.McpX client = connector.Connect(info);
            connector.EnsureConnected(info);
            Assert.AreSame(client, connector.Connect(info));
            Assert.IsTrue(info.IsConnected());
            var single = Task.Run(() => item.Read(info));
            using var peer = await listener.AcceptTcpClientAsync(token);
            var stream = peer.GetStream();
            await Exchange(stream, token, subheader,
                new byte[] { 1, 4, 0, 0, 200, 0, 0, 0xA8, 1, 0 }, new byte[] { 42, 0 });
            Assert.AreEqual((short)42, await single.WaitAsync(token));
            Assert.AreEqual((short)42, item.Data);

            var batch = Task.Run(() => array.Read(info));
            await Exchange(stream, token, subheader,
                new byte[] { 1, 4, 0, 0, 210, 0, 0, 0xA8, 2, 0 }, new byte[] { 1, 0, 254, 255 });
            CollectionAssert.AreEqual(new short[] { 1, -2 }, await batch.WaitAsync(token));
            Assert.AreEqual((short)-2, array.DataItems[1].Data);

            short[] input = [9];
            var prefix = Task.Run(() => array.Write(info, input));
            await Exchange(stream, token, subheader, [1, 0x14, 0, 0, 210, 0, 0, 0xA8, 1, 0, 9, 0], [],
                () => input[0] = 11);
            Assert.IsTrue(await prefix.WaitAsync(token));
            Assert.AreEqual((short)9, array.GetStates()[0].LastWriteValue);
            Assert.AreEqual((short)1, array.DataItems[0].Data);
            Assert.AreEqual(PlcWriteReadback.Pending, array.GetStates()[0].WriteReadback);
            Assert.IsNull(array.GetStates()[1].LastWriteAt);
            var readback = Task.Run(() => array.ReadResult(info));
            await Exchange(stream, token, subheader, [1, 4, 0, 0, 210, 0, 0, 0xA8, 2, 0], [9, 0, 254, 255]);
            Assert.IsTrue((await readback.WaitAsync(token)).IsSuccess);
            Assert.AreEqual(PlcWriteReadback.Matched, array.GetStates()[0].WriteReadback);

            var write = Task.Run(() => item.Write(info, (short)0x1234));
            await Exchange(stream, token, subheader,
                new byte[] { 1, 0x14, 0, 0, 200, 0, 0, 0xA8, 1, 0, 0x34, 0x12 }, Array.Empty<byte>());
            Assert.IsTrue(await write.WaitAsync(token));
            Assert.AreEqual((short)0x1234, item.Data);
            info.Disconnect();
            Assert.IsFalse(info.IsConnected());
            Assert.AreEqual(0, await stream.ReadAsync(new byte[1], token));
        }
        finally { info.Disconnect(); }
    }

    [TestMethod]
    public async Task LoadedXmlReadsZeroAndClosesTcpSession()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        var path = Path.Combine(AppContext.BaseDirectory, "config", "Mc.xml");
        var line = PlcConfig.LoadFile<ConfigLoadingTests.Line>(path, "Mc");
        var info = (McConnectInfo)line.Connection.Single();
        info.Address = IPAddress.Loopback.ToString();
        info.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        try
        {
            var first = Task.Run(() => line.Speed.ReadResult());
            using var peer = await listener.AcceptTcpClientAsync(token);
            var stream = peer.GetStream();
            await Exchange(stream, token, 0x50,
                new byte[] { 1, 4, 0, 0, 200, 0, 0, 0xA8, 1, 0 }, new byte[] { 0, 0 });
            var result = await first.WaitAsync(token);
            Assert.IsTrue(result.IsSuccess, result.Error?.Message);
            Assert.AreEqual((short)0, result.Value);
            await line.StopAsync();
            Assert.IsFalse(info.IsConnected());
            Assert.AreEqual(0, await stream.ReadAsync(new byte[1], token));
        }
        finally { info.Disconnect(); }
    }

    // Echo the route and, for 4E, the serial number. Check the command, D address, count and payload.
    internal static async Task Exchange(NetworkStream stream, CancellationToken token,
        int subheader, byte[] command, byte[] words, Action? beforeReply = null)
    {
        var header = new byte[subheader == 0x50 ? 9 : 13];
        await stream.ReadExactlyAsync(header, token);
        Assert.AreEqual(subheader, (int)header[0]);
        Assert.AreEqual(command.Length + 2, (int)BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(header.Length - 2)));
        var body = new byte[command.Length + 2];
        await stream.ReadExactlyAsync(body, token);
        CollectionAssert.AreEqual(command, body[2..]);
        beforeReply?.Invoke();
        header[0] |= 0x80;
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(header.Length - 2), checked((ushort)(2 + words.Length)));
        await stream.WriteAsync(header.Concat(new byte[2]).Concat(words).ToArray(), token);
    }
}
