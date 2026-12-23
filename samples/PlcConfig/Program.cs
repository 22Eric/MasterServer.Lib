using System.Xml.Serialization;
using MasterServer.Lib.Plc;

string[] modules = ["S7Net", "Mc", "Modbus", "ModbusRtu"];
var module = args.Length == 0 ? "S7Net" :
    modules.SingleOrDefault(m => m.Equals(args[0], StringComparison.OrdinalIgnoreCase));
if (module is null || args.Length > 1)
{
    Console.Error.WriteLine("用法: PlcConfig [S7Net|Mc|Modbus|ModbusRtu]");
    return 2;
}

Installer.Install(module);
var serializer = new XmlSerializer(typeof(Line), Installer.ExtraXmlTypes.Distinct().ToArray());
var path = Path.Combine(AppContext.BaseDirectory, "config", module + ".xml");
using var file = File.OpenRead(path);
var line = (Line)serializer.Deserialize(file)!;
try
{
    line.InitializeArrayNodes();
    if (line.Connection.Count != 1 || string.IsNullOrWhiteSpace(line.Speed.Addr) ||
        line.Counts.DataItems.Count != 2 || line.Counts.DataItems.Any(item => item.ParentConfig != line))
        throw new InvalidDataException("请检查连接、速度点和两个计数项。");
    Console.WriteLine($"{module} 配置就绪，速度地址 {line.Speed.Addr}，计数项 {line.Counts.DataItems.Count} 个。未连接设备。");
    return 0;
}
finally
{
    await line.StopAsync();
}

public sealed class Line : BasePlcConfig
{
    public DataItem<short> Speed { get; set; } = null!;
    public ArrayNode<short> Counts { get; set; } = null!;
}
