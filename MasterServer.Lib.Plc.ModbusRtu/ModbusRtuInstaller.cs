using MasterServer.Lib.Plc.Modbus;
using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.ModbusRtu
{
    /// <summary>注册 Modbus RTU 的 XML 类型。应用加载时使用模块名 ModbusRtu。</summary>
    public class ModbusRtuInstaller : Installer
    {
        static ModbusRtuInstaller()
        {
            Installer.ExtraXmlTypes.Add(typeof(ModbusArray<short>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusArray<ushort>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusArray<bool>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusArray<float>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusArray<double>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusArray<int>));

            Installer.ExtraXmlTypes.Add(typeof(ModbusItem<short>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusItem<ushort>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusItem<bool>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusItem<float>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusItem<double>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusItem<int>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusItem<string>));
            Installer.ExtraXmlTypes.Add(typeof(ModbusRtuConnectInfo));
        }
    }
}