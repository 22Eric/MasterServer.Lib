using System.ComponentModel;
using System.Reflection;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MasterServer.Lib.Plc.Tests;

[TestClass]
public class ApiDocumentationTests
{
    private static readonly string[] Packages =
    {
        "MasterServer.Lib.Ioc", "MasterServer.Lib.Logging", "MasterServer.Lib.Logging.NLog",
        "MasterServer.Lib.Utils", "MasterServer.Lib.Plc", "MasterServer.Lib.Plc.Mc",
        "MasterServer.Lib.Plc.Modbus", "MasterServer.Lib.Plc.ModbusRtu", "MasterServer.Lib.Plc.S7Net"
    };

    private static Dictionary<string, XElement> ReadDocumentation(string assembly)
    {
        var xml = XDocument.Load(Path.Combine(AppContext.BaseDirectory, assembly + ".xml"));
        Assert.AreEqual(assembly, xml.Root?.Element("assembly")?.Element("name")?.Value);
        return xml.Descendants("member").ToDictionary(m => (string)m.Attribute("name")!);
    }

    // XML documentation IDs use different notation for open types, generic arguments and out parameters.
    private static string ParameterId(Type t)
    {
        if (t.IsByRef) return ParameterId(t.GetElementType()!) + "@";
        if (t.IsArray) return ParameterId(t.GetElementType()!) + "[]";
        if (t.IsGenericParameter) return (t.DeclaringMethod == null ? "`" : "``") + t.GenericParameterPosition;
        if (!t.IsGenericType) return t.FullName!;
        return t.GetGenericTypeDefinition().FullName!.Split('`')[0] +
            "{" + string.Join(",", t.GetGenericArguments().Select(ParameterId)) + "}";
    }

    private static string Parameters(ParameterInfo[] parameters) => parameters.Length == 0 ? "" :
        "(" + string.Join(",", parameters.Select(p => ParameterId(p.ParameterType))) + ")";

    private static void CheckNames(XElement entry, string tag, IEnumerable<string?> expected)
    {
        CollectionAssert.AreEquivalent(expected.ToArray(),
            entry.Elements(tag).Select(e => (string?)e.Attribute("name")).ToArray(), entry.Attribute("name")!.Value);
    }

    [TestMethod]
    public void PublicApiHasChineseIntelliSenseAndDocumentedArguments()
    {
        foreach (var package in Packages)
        {
            var docs = ReadDocumentation(package);
            foreach (var (id, member) in docs)
            {
                Assert.IsNotNull(member.Element("summary"), id);
                foreach (var element in member.Elements().Where(e => e.Name.LocalName is
                    "summary" or "param" or "typeparam" or "returns" or "exception"))
                    Assert.IsTrue(element.Value.Any(c => c is >= '一' and <= '鿿'), $"{id} {element.Name}");
            }

            foreach (var type in Assembly.Load(package).GetExportedTypes())
            {
                var name = type.FullName!;
                CheckNames(docs["T:" + name], "typeparam", type.GetGenericArguments().Select(a => a.Name));
                const BindingFlags flags = BindingFlags.DeclaredOnly | BindingFlags.Public |
                    BindingFlags.Static | BindingFlags.Instance;
                foreach (var method in type.GetMethods(flags).Where(m => !m.IsSpecialName))
                {
                    var suffix = method.IsGenericMethod ? "``" + method.GetGenericArguments().Length : "";
                    var id = $"M:{name}.{method.Name}{suffix}" + Parameters(method.GetParameters());
                    var entry = docs[id];
                    CheckNames(entry, "param", method.GetParameters().Select(p => p.Name));
                    CheckNames(entry, "typeparam", method.GetGenericArguments().Select(t => t.Name));
                    if (method.ReturnType != typeof(void)) Assert.IsNotNull(entry.Element("returns"), id);
                }
                foreach (var ctor in type.GetConstructors(flags).Where(c => c.GetParameters().Length > 0))
                    CheckNames(docs[$"M:{name}.#ctor" + Parameters(ctor.GetParameters())], "param",
                        ctor.GetParameters().Select(p => p.Name));
                foreach (var prop in type.GetProperties(flags))
                    CheckNames(docs[$"P:{name}.{prop.Name}" + Parameters(prop.GetIndexParameters())],
                        "param", prop.GetIndexParameters().Select(p => p.Name));
                foreach (var field in type.GetFields(flags).Where(f => !f.IsSpecialName))
                    Assert.IsTrue(docs.ContainsKey($"F:{name}.{field.Name}"), field.Name);
            }
        }
    }

    [TestMethod]
    public void LegacyReadsPointToMatchingRecommendedOverloads()
    {
        var docs = ReadDocumentation("MasterServer.Lib.Plc");
        foreach (var type in new[] { "DataItem`1", "ArrayNode`1" })
        foreach (var args in new[] { "", "(MasterServer.Lib.Plc.ConnectInfo)" })
        {
            var name = $"M:MasterServer.Lib.Plc.{type}.Read";
            string preferred = name + "Result" + args;
            var summary = docs[name + args].Element("summary")!;
            StringAssert.Contains(summary.Value, "【兼容】");
            Assert.AreEqual(preferred, (string?)summary.Element("see")?.Attribute("cref"));
            StringAssert.Contains(docs[preferred].Element("summary")!.Value, "【推荐】");
        }
    }

    [TestMethod]
    public void NoAdditionalDeprecationsOrHiddenApis()
    {
        var members = Packages.SelectMany(p => Assembly.Load(p).GetExportedTypes())
            .SelectMany(t => t.GetMembers(BindingFlags.DeclaredOnly | BindingFlags.Public |
                BindingFlags.Instance | BindingFlags.Static).Append(t)).ToList();
        string[] Names(Func<MemberInfo, bool> predicate) => members.Where(predicate)
            .Select(m => $"{m.DeclaringType?.FullName}.{m.Name}").ToArray();
        CollectionAssert.AreEquivalent(new[] { "MasterServer.Lib.Utils.EncryptUtils.ComputeMD5" },
            Names(m => m.IsDefined(typeof(ObsoleteAttribute), false)));
        CollectionAssert.AreEquivalent(new[] { "MasterServer.Lib.Plc.Mc.McConnector.Connect",
            "MasterServer.Lib.Plc.Mc.McConnectInfo.ResolveRequestFrame" },
            Names(m => m.GetCustomAttribute<EditorBrowsableAttribute>()?.State == EditorBrowsableState.Never));
    }
}
