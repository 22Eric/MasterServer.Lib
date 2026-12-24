using System.Collections;
using System.Xml.Serialization;
using MasterServer.Lib.Plc.Mc;
using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.ModbusRtu;
using MasterServer.Lib.Plc.S7Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests;

[TestClass]
public partial class ProtocolTests
{
    [DataTestMethod]
    [DataRow("A", "B", null)]
    [DataRow("A", "B", "missing")]
    [DataRow("A", "A", "A")]
    [DataRow("A", " ", "A")]
    [DataRow("A", "B", "A")]
    public void RejectAmbiguousMissingDuplicateAndWrongProtocolBindings(string a, string b, string? selected)
    {
        var config = new Config
        {
            Connection = new() { new McConnectInfo { Id = a }, new ModbusConnectInfo { Id = b } },
            TestShort = new ModbusItem<short> { Addr = "1", ConnectionId = selected }
        };
        Assert.ThrowsException<InvalidOperationException>(config.InitializeArrayNodes);
    }

    [TestMethod]
    public void XmlBindingPreservesConnectionIdAndRejectsMismatchedArrayChild()
    {
        var serializer = new XmlSerializer(typeof(Config), new[]
        {
            typeof(ModbusConnectInfo), typeof(ModbusArray<short>), typeof(ModbusItem<short>)
        });
        using var reader = new StringReader("""
            <Config xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Connection xsi:type="ModbusConnectInfo"><Id>A</Id></Connection>
              <Connection xsi:type="ModbusConnectInfo"><Id>B</Id></Connection>
              <TestShort xsi:type="ModbusItemOfInt16" Addr="5" ConnectionId="A"/>
              <TestShortArray xsi:type="ModbusArrayOfInt16" Addr="1" ConnectionId="B">
                <DataItem xsi:type="ModbusItemOfInt16" Addr="1"/>
              </TestShortArray>
            </Config>
            """);
        var config = (Config)serializer.Deserialize(reader)!;
        config.InitializeArrayNodes();
        Assert.AreEqual("A", config.TestShort!.ConnectionId);
        Assert.AreEqual("B", config.TestShortArray!.ConnectionId);
        config.TestShortArray.DataItems[0].ConnectionId = "A";
        Assert.ThrowsException<InvalidOperationException>(config.InitializeArrayNodes);
    }

    [TestMethod]
    public void EmptyXmlArrayFailsDuringBinding()
    {
        var serializer = new XmlSerializer(typeof(Config), new[] { typeof(ModbusArray<short>) });
        using var reader = new StringReader("""
            <Config xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <TestShortArray xsi:type="ModbusArrayOfInt16" Addr="1" />
            </Config>
            """);
        var config = (Config)serializer.Deserialize(reader)!;
        var error = Assert.ThrowsException<InvalidOperationException>(config.InitializeArrayNodes);
        StringAssert.Contains(error.Message, "TestShortArray.DataItems");
    }

    [TestMethod]
    public void TopLevelItemWithoutProtocolFailsAtBinding()
    {
        var serializer = new XmlSerializer(typeof(Config));
        using var reader = new StringReader("<Config><TestShort Addr='5'/></Config>");
        var config = (Config)serializer.Deserialize(reader)!;
        var error = Assert.ThrowsException<InvalidOperationException>(config.InitializeArrayNodes);
        StringAssert.Contains(error.Message, "TestShort");
        StringAssert.Contains(error.Message, "xsi:type");
    }

    [TestMethod]
    public void InvalidConnectionAndMissingAddressFailBeforeIo()
    {
        var config = new Config
        {
            Connection = new() { new McConnectInfo() },
            TestShort = new ModbusItem<short> { Addr = "5" }
        };
        Assert.ThrowsException<InvalidOperationException>(config.InitializeArrayNodes);
        config.Connection = new() { new ModbusConnectInfo() };
        config.TestShort.Addr = " ";
        Assert.ThrowsException<InvalidOperationException>(config.InitializeArrayNodes);
    }

    [TestMethod]
    public void RtuUsesModbusItemsAndAllowsAddresslessArrayChildren()
    {
        var child = new DataItem<short>();
        var config = new Config
        {
            Connection = new() { new ModbusRtuConnectInfo() },
            TestShort = new ModbusItem<short> { Addr = "2" },
            TestShortArray = new ModbusArray<short> { Addr = "3", DataItems = new() { child } }
        };
        config.InitializeArrayNodes();
        Assert.AreSame(config, config.TestShort.ParentConfig);
        Assert.AreSame(config, child.ParentConfig);
    }

    [TestMethod]
    public async Task StoppingFromQualityCallbackPreventsPublishingThatSample()
    {
        using var item = new SampleItem();
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var quality = item.PollingQualityChanged.Subscribe(_ =>
        {
            item.StopPolling();
            stopped.TrySetResult();
        });
        item.StartPolling(TimeSpan.FromMilliseconds(5));
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsFalse(item.IsPolling);
        Assert.AreEqual(0, item.Data);
    }

    private sealed class SampleItem : DataItem<int>
    {
        public override Task<int> ReadAsync() => Task.FromResult(17);
    }

    [TestMethod]
    public void S7HandlesScalarArraysAndRejectsIncompleteData()
    {
        Assert.AreEqual((short)258, S7Array<short>.Decode((short)258, 1).Single());
        Assert.IsTrue(S7Array<bool>.Decode(true, 1).Single());
        var expected = new[] { true, false, true };
        CollectionAssert.AreEqual(expected, S7Array<bool>.Decode(new BitArray(expected), 3));
        Assert.ThrowsException<InvalidDataException>(() => S7Array<int>.Decode(new[] { 1 }, 2));
        Assert.ThrowsException<InvalidDataException>(() => S7Array<int>.Decode(null!, 1));
        Assert.ThrowsException<InvalidDataException>(() => S7Array<bool>.Decode(new BitArray(8), 9));
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(16)]
    [DataRow(17)]
    public void S7BitWritesAdvanceBytesAndPreserveNeighborBits(int length)
    {
        var writes = new List<(int Offset, int Bit, bool Value)>();
        var bits = Enumerable.Range(0, length).Select(i => i % 3 == 0).ToArray();
        S7Array<bool>.WriteBits(20, bits, (offset, bit, value) => writes.Add((offset, bit, value)));
        Assert.AreEqual(length, writes.Count);
        for (int i = 0; i < length; i++)
        {
            var write = writes[i];
            Assert.IsTrue(write.Bit is >= 0 and < 8);
            Assert.AreEqual(160 + i, write.Offset * 8 + write.Bit);
            Assert.AreEqual(bits[i], write.Value);
        }
    }

    [TestMethod]
    public void RejectOutOfRangeWritesBeforeOpeningConnection()
    {
        Assert.IsFalse(new S7Item<bool> { Addr = "0", BitAdr = 8 }.Write(null!, true));
        Assert.IsFalse(new S7Item<int> { Addr = "2097150" }.Write(null!, 1));
        Assert.IsFalse(new S7Item<string> { Addr = "0", Length = 2 }.Write(null!, "abc"));
        var nodes = new ArrayNode<int>[] { new S7Array<int>(), new McArray<int>() };
        foreach (var node in nodes)
        {
            node.DataItems = new() { new DataItem<int>() };
            node.Addr = "1";
            Assert.IsFalse(node.Write(null!, new[] { 1, 2 }));
        }
    }

    [TestMethod]
    public void McStringLimitUsesShiftJisBytes()
    {
        Assert.IsTrue(McItem<string>.FitsString("ab", 1));
        Assert.IsTrue(McItem<string>.FitsString("日", 1));
        Assert.IsFalse(McItem<string>.FitsString("日本", 1));
        Assert.IsFalse(McItem<string>.FitsString("abc", 1));
        Assert.IsFalse(McItem<string>.FitsString("😀", 4));
    }

    public sealed class Config : BasePlcConfig
    {
        public DataItem<short>? TestShort { get; set; }
        public ArrayNode<short>? TestShortArray { get; set; }
    }
}
