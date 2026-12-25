using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Mc
{
    /// <summary>注册三菱 MC 的 XML 类型。应用加载时使用模块名 Mc。</summary>
    public class McInstaller : Installer
    {
        static McInstaller()
        {
            // 注册MC协议的数组类型
            Installer.ExtraXmlTypes.Add(typeof(McArray<short>));
            Installer.ExtraXmlTypes.Add(typeof(McArray<ushort>));
            Installer.ExtraXmlTypes.Add(typeof(McArray<bool>));
            Installer.ExtraXmlTypes.Add(typeof(McArray<float>));
            Installer.ExtraXmlTypes.Add(typeof(McArray<double>));
            Installer.ExtraXmlTypes.Add(typeof(McArray<int>));
            Installer.ExtraXmlTypes.Add(typeof(McArray<uint>));

            // 注册MC协议的数据项类型
            Installer.ExtraXmlTypes.Add(typeof(McItem<short>));
            Installer.ExtraXmlTypes.Add(typeof(McItem<ushort>));
            Installer.ExtraXmlTypes.Add(typeof(McItem<bool>));
            Installer.ExtraXmlTypes.Add(typeof(McItem<float>));
            Installer.ExtraXmlTypes.Add(typeof(McItem<double>));
            Installer.ExtraXmlTypes.Add(typeof(McItem<int>));
            Installer.ExtraXmlTypes.Add(typeof(McItem<uint>));
            Installer.ExtraXmlTypes.Add(typeof(McItem<string>));

            // 注册MC协议的连接信息类型
            Installer.ExtraXmlTypes.Add(typeof(McConnectInfo));
        }
    }
}
