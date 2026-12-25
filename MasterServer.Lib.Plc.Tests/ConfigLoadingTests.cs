using System.Text;
using System.Xml.Serialization;
using MasterServer.Lib.Plc.Mc;
using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.ModbusRtu;
using MasterServer.Lib.Plc.S7Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests;

[TestClass]
public class ConfigLoadingTests
{
    [XmlInclude(typeof(LocalS7))]
    [XmlInclude(typeof(LocalMc))]
    [XmlInclude(typeof(LocalModbus))]
    public sealed class Line : BasePlcConfig
    {
        public DataItem<short> Speed { get; set; } = null!;
        public ArrayNode<short> Counts { get; set; } = null!;
    }

    // Exercise the real XML, connection selection and driver checks. Only the final I/O is simulated.
    public sealed class LocalS7 : S7Item<short>
    {
        protected override short ReadChecked(ConnectInfo connection) =>
            CacheRead(connection is S7ConnectInfo ? (short)0 : throw new InvalidOperationException());
    }

    public sealed class LocalMc : McItem<short>
    {
        protected override short ReadChecked(ConnectInfo connection) =>
            CacheRead(connection is McConnectInfo ? (short)0 : throw new InvalidOperationException());
    }

    public sealed class LocalModbus : ModbusItem<short>
    {
        protected override short ReadChecked(ConnectInfo connection) =>
            CacheRead(connection is ModbusConnectInfo || connection is ModbusRtuConnectInfo
                ? (short)0 : throw new InvalidOperationException());
    }

    private static MemoryStream Xml(string xml) => new(Encoding.UTF8.GetBytes(xml));

    [DataTestMethod]
    [DataRow("Modbus", "Modbus", typeof(ModbusConnectInfo))]
    [DataRow("ModbusRtu", "Modbus", typeof(ModbusRtuConnectInfo))]
    [DataRow("S7Net", "S7", typeof(S7ConnectInfo))]
    [DataRow("Mc", "Mc", typeof(McConnectInfo))]
    public async Task SampleLoadsBindsAndReadsWithSimulatedTransport(string module, string driver, Type expected)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "config", module + ".xml");
        var original = PlcConfig.LoadFile<Line>(path, module);
        Assert.AreEqual(expected, original.Connection.Single().GetType());
        Assert.AreSame(original, original.Speed.ParentConfig);
        Assert.AreSame(original, original.Counts["B"].ParentConfig);
        Assert.AreEqual(1, original.Counts["B"].Index);
        Assert.IsFalse(original.Connection.Single().IsConnected());
        await original.StopAsync();

        var xml = File.ReadAllText(path).Replace(driver + "ItemOfInt16", "Local" + driver);
        using var input = Xml(xml);
        var line = PlcConfig.Load<Line>(input, module, module);
        Assert.IsTrue(input.CanRead);
        try
        {
            Assert.AreEqual("Local" + driver, line.Speed.GetType().Name);
            line.Speed.Data = 42;
            var result = line.Speed.ReadResult();
            Assert.IsTrue(result.IsSuccess, result.Error?.Message);
            Assert.AreEqual(PlcReadFailure.None, result.Failure);
            Assert.IsNull(result.Error);
            Assert.AreEqual((short)0, result.Value);
            Assert.AreEqual((short)0, line.Speed.Data);
        }
        finally { await line.StopAsync(); }
    }

    [TestMethod]
    public void StrictLoadCollectsIssuesAndLegacyBindingRemainsAvailable()
    {
        const string xml = """
            <Line xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Speed xsi:type="S7ItemOfInt16" Addr="DB1.DBW2"/>
              <Counts xsi:type="S7ArrayOfInt16" Addr="0">
                <DataItem Name="A"/><DataItem Name="A"/>
              </Counts>
            </Line>
            """;
        using var strict = Xml(xml);
        var error = Assert.ThrowsException<PlcConfigException>(() => PlcConfig.Load<Line>(strict, "S7Net"));
        CollectionAssert.AreEquivalent(new[] { "Speed.ConnectionId", "Speed.Addr", "Counts.ConnectionId",
            "Counts.DataItems[1].Name" }, error.Errors.Select(e => e.Path).ToArray());
        StringAssert.Contains(error.Message, "DB=1");
        StringAssert.Contains(error.Message, "Counts.DataItems[0].Name");
        StringAssert.Contains(error.Message, "A");

        Installer.Install("S7Net");
        using var legacy = Xml(xml);
        var line = PlcConfig.Load<Line>(legacy, validate: false);
        Assert.AreSame(line.Counts.DataItems[0], line.Counts["A"]);
        Assert.ThrowsException<InvalidOperationException>(() => line.Speed.TryRead(out _));
        Assert.AreEqual(PlcReadFailure.Binding, line.Speed.ReadResult().Failure);
        var conn = new S7ConnectInfo { Address = "127.0.0.1" };
        Assert.IsFalse(line.Speed.TryRead(conn, out _));
        Assert.AreEqual(PlcReadFailure.Configuration, line.Speed.ReadResult(conn).Failure);
    }

    [TestMethod]
    public void ValidationDoesNotPartiallyBindOrModifyPoints()
    {
        var line = new Line
        {
            Connection = new() { new ModbusConnectInfo { Address = "invalid", SlaveId = "999" },
                new McConnectInfo { Id = "B", RequestFrame = "9E" }, null! },
            Speed = new ModbusItem<short> { Addr = "1", ConnectionId = "B", Data = 9 },
            Counts = new ModbusArray<short> { Addr = "65535", ConnectionId = "missing",
                DataItems = new() { new() { Index = 9 }, null! } }
        };
        var errors = line.Validate().Select(e => e.Path).ToArray();
        CollectionAssert.IsSubsetOf(new[] { "Connection[0].Id", "Connection[0].Address", "Connection[0].Port",
            "Connection[0].SlaveId", "Connection[1].RequestFrame", "Connection[2]", "Speed.ConnectionId",
            "Counts.ConnectionId", "Counts.DataItems[1]", "Counts.Addr" }, errors);
        Assert.IsNull(line.Speed.ParentConfig);
        Assert.IsNull(line.Counts.ParentConfig);
        Assert.AreEqual((short)9, line.Speed.Data);
        Assert.AreEqual(9, line.Counts.DataItems[0].Index);
    }

    [TestMethod]
    public void DuplicateIdsAndConflictingChildrenHavePaths()
    {
        var line = new Line
        {
            Connection = new() { new McConnectInfo { Id = "X", Address = "127.0.0.1" },
                new McConnectInfo { Id = "X", Address = "127.0.0.1" } },
            Counts = new McArray<short> { Addr = "D1", ConnectionId = "X",
                DataItems = new() { new() { ConnectionId = "Y" }, new S7Item<short>() } }
        };
        Assert.IsTrue(line.Validate().Any(e => e.Path == "Connection[1].Id"));
        line.Connection[1].Id = "Y";
        CollectionAssert.AreEquivalent(new[] { "Counts.DataItems[0].ConnectionId", "Counts.DataItems[1]" },
            line.Validate().Select(e => e.Path).ToArray());
    }

    [TestMethod]
    public void ValidationChecksExplicitChildAddressesAndAllowsDisplayItems()
    {
        var line = new Line
        {
            Connection = new() { new McConnectInfo { Address = "127.0.0.1" } },
            Counts = new McArray<short> { Addr = "D1", DataItems = new()
                { new(), new McItem<short> { Addr = "D1A" }, new McItem<short>() } }
        };
        CollectionAssert.AreEqual(new[] { "Counts.DataItems[1].Addr" },
            line.Validate().Select(e => e.Path).ToArray());
        line.Counts.DataItems[1].Addr = "D2";
        Assert.AreEqual(0, line.Validate().Count);
        var failed = line.Counts.ReadResult(line.Connection.Single());
        Assert.AreEqual(PlcReadFailure.Configuration, failed.Failure);
        StringAssert.Contains(failed.Error.Message, "InitializeDataItems");
        line.InitializeArrayNodes();
        Assert.AreEqual(2, line.Counts.DataItems[2].Index);
    }

    [TestMethod]
    public void StrictValidationCoversS7BitsLengthAndModbusWidth()
    {
        var s7 = new S7ConnectInfo { Address = "127.0.0.1" };
        var bit = new S7Item<bool> { Addr = "0", DB = -1, BitAdr = 8 };
        var result = bit.ReadResult(s7);
        Assert.AreEqual(PlcReadFailure.Configuration, result.Failure);
        CollectionAssert.AreEquivalent(new[] { "Point.DB", "Point.BitAdr" },
            ((PlcConfigException)result.Error).Errors.Select(e => e.Path).ToArray());
        Assert.AreEqual(PlcReadFailure.Configuration,
            new S7Item<string> { Addr = "2", Length = 255 }.ReadResult(s7).Failure);
        var tcp = new ModbusConnectInfo { Address = "127.0.0.1", Port = 502, SlaveId = "1" };
        Assert.AreEqual(PlcReadFailure.Configuration,
            new ModbusItem<int> { Addr = "65535" }.ReadResult(tcp).Failure);
        Assert.IsFalse(s7.IsConnected());
        Assert.IsFalse(tcp.IsConnected());
    }

    [TestMethod]
    public void SerialSettingsAreCheckedTogetherWithoutOpeningPort()
    {
        var line = new Line { Connection = new() { new ModbusRtuConnectInfo
            { SlaveId = "0", DataBits = 10, Parity = "invalid", StopBits = "None" } } };
        CollectionAssert.AreEquivalent(new[] { "SlaveId", "PortName", "BaudRate", "DataBits", "Parity", "StopBits" }
            .Select(field => "Connection[0]." + field).ToArray(), line.Validate().Select(e => e.Path).ToArray());
    }

    [TestMethod]
    public void MalformedXmlAndDtdAreRejectedWithoutTakingOwnershipOfStream()
    {
        foreach (string xml in new[] { "<Line>", "<!DOCTYPE Line [<!ENTITY x 'x'>]><Line/>" })
        {
            using var input = Xml(xml);
            Assert.ThrowsException<InvalidOperationException>(() => PlcConfig.Load<Line>(input));
            Assert.IsTrue(input.CanRead);
        }
    }
}
