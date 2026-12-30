using System.Text;
using System.Xml.Linq;
using System.Xml.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

// 仅使用 2.4.1 公开 API，便于同一份用例独立对照已发布的包。全程不连接设备。
[TestClass, DoNotParallelize, TestCategory("PlcGroup")]
public class PollingXmlCompatibilityTests
{
    public sealed class Line : BasePlcConfig
    {
        public DataItem<short> Speed { get; set; } = null!;
        public ArrayNode<short> Counts { get; set; } = null!;
    }

    private static string SamplePath(string module) =>
        Path.Combine(AppContext.BaseDirectory, "config", module + ".xml");

    private static XElement Sample(string module) => XElement.Load(SamplePath(module));

    private static Line Load(XElement root, bool validate)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(root.ToString()));
        var line = PlcConfig.Load<Line>(input, validate);
        Assert.IsTrue(input.CanRead);
        Assert.AreSame(line, line.Speed.ParentConfig);
        Assert.AreSame(line, line.Counts["B"].ParentConfig);
        return line;
    }

    private static XElement Save(XmlSerializer serializer, Line line)
    {
        using var output = new MemoryStream();
        serializer.Serialize(output, line);
        output.Position = 0;
        return XElement.Load(output);
    }

    [DataTestMethod]
    [DataRow("S7Net")]
    [DataRow("Mc")]
    [DataRow("Modbus")]
    [DataRow("ModbusRtu")]
    public void OnlyTheTemplateOptsIntoGroupingAndKeepsTheLimitOnResave(string module)
    {
        var root = Sample(module);
        var xml = root.Elements("Connection").Single();
        Assert.AreEqual("true", xml.Elements("AutoGroupPolling").Single().Value);
        Assert.AreEqual("32", xml.Elements("MaxPollingGroupLength").Single().Value);

        var template = PlcConfig.LoadFile<Line>(SamplePath(module), module);
        var configured = template.Connection.Single();
        Assert.AreEqual((true, (ushort)32), (configured.AutoGroupPolling, configured.MaxPollingGroupLength));
        var serializer = new XmlSerializer(typeof(Line), Installer.ExtraXmlTypes.Distinct().ToArray());
        var restored = Load(Save(serializer, template), true).Connection.Single();
        Assert.AreEqual((true, (ushort)32), (restored.AutoGroupPolling, restored.MaxPollingGroupLength));

        // 原模板不含这两个元素。先加载新模板，确保不会改变后续反序列化或构造的缺省值。
        xml.Element("AutoGroupPolling")!.Remove();
        xml.Element("MaxPollingGroupLength")!.Remove();
        var legacy = Load(root, true).Connection.Single();
        var created = (ConnectInfo)Activator.CreateInstance(configured.GetType())!;
        Assert.AreEqual((false, (ushort)0), (legacy.AutoGroupPolling, legacy.MaxPollingGroupLength));
        Assert.AreEqual((false, (ushort)0), (created.AutoGroupPolling, created.MaxPollingGroupLength));
    }

    [DataTestMethod]
    [DataRow("S7Net")]
    [DataRow("Mc")]
    [DataRow("Modbus")]
    [DataRow("ModbusRtu")]
    public void MissingFieldsKeepTheirOwnLegacyDefaultsAcrossLoadersAndResave(string module)
    {
        Installer.Install(module);
        var serializer = new XmlSerializer(typeof(Line), Installer.ExtraXmlTypes.Distinct().ToArray());
        var root = Sample(module);
        var connection = root.Element("Connection")!;
        foreach (bool? enabled in new bool?[] { null, false, true })
        foreach (int? length in new int?[] { null, 0, 17, 32, 65535 })
        {
            connection.SetElementValue("AutoGroupPolling", enabled);
            connection.SetElementValue("MaxPollingGroupLength", length);
            var expected = (enabled ?? false, (ushort)(length ?? 0));
            string context = $"{module}, switch={enabled}, length={length}";
            void Check(Line line)
            {
                var c = line.Connection.Single();
                Assert.AreEqual(expected, (c.AutoGroupPolling, c.MaxPollingGroupLength), context);
            }

            var strict = Load(root, true);
            Check(strict);
            Check(Load(root, false));
            using var reader = root.CreateReader();
            var manual = (Line)serializer.Deserialize(reader)!;
            Check(manual);
            manual.InitializeArrayNodes();
            Check(manual);

            // 2.4.x 写出时会丢失显式 false 和 0 的存在信息，重载仍须得到相同的有效值。
            var saved = Save(serializer, strict);
            var savedConnection = saved.Element("Connection")!;
            Assert.AreEqual(enabled == true, savedConnection.Element("AutoGroupPolling") != null, context);
            Assert.AreEqual(length > 0, savedConnection.Element("MaxPollingGroupLength") != null, context);
            Check(Load(saved, true));
        }
    }

    [TestMethod]
    public void MigratingAndRollingBackOneConnectionPreservesTheOtherConnectionAndPointBindings()
    {
        Installer.Install("Modbus");
        var root = Sample("Modbus");
        var first = root.Element("Connection")!;
        first.SetElementValue("AutoGroupPolling", null);
        first.SetElementValue("MaxPollingGroupLength", null);
        var second = new XElement(first);
        second.SetElementValue("Id", "line2");
        second.SetElementValue("AutoGroupPolling", true);
        second.SetElementValue("MaxPollingGroupLength", 17);
        first.AddAfterSelf(second);
        root.Element("Speed")!.SetAttributeValue("ConnectionId", "line1");
        root.Element("Counts")!.SetAttributeValue("ConnectionId", "line2");
        var serializer = new XmlSerializer(typeof(Line), Installer.ExtraXmlTypes.Distinct().ToArray());
        foreach (var (enabled, length) in new[] { (false, 0), (true, 32), (false, 32), (false, 0) })
        {
            var line = Load(root, true);
            var selected = line.Connection.Single(c => c.Id == "line1");
            selected.AutoGroupPolling = enabled;
            selected.MaxPollingGroupLength = (ushort)length;
            root = Save(serializer, line);
            var restored = Load(root, true);
            Assert.AreEqual("line1", restored.Speed.ConnectionId);
            Assert.AreEqual("line2", restored.Counts.ConnectionId);
            var a = restored.Connection.Single(c => c.Id == "line1");
            var b = restored.Connection.Single(c => c.Id == "line2");
            Assert.AreEqual((enabled, (ushort)length), (a.AutoGroupPolling, a.MaxPollingGroupLength));
            Assert.AreEqual((true, (ushort)17), (b.AutoGroupPolling, b.MaxPollingGroupLength));
        }
    }

    [DataTestMethod]
    [DataRow("AutoGroupPolling", "yes")]
    [DataRow("MaxPollingGroupLength", "-1")]
    [DataRow("MaxPollingGroupLength", "65536")]
    public void InvalidValuesAreNotMissingFields(string field, string value)
    {
        Installer.Install("Modbus");
        var root = Sample("Modbus");
        root.Element("Connection")!.SetElementValue(field, value);
        foreach (bool validate in new[] { true, false })
            Assert.ThrowsException<InvalidOperationException>(() => Load(root, validate));
    }
}
