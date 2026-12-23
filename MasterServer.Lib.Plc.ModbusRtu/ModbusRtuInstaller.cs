using MasterServer.Lib.Plc.Modbus;
using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.ModbusRtu
{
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