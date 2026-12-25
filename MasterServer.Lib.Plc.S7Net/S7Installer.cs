using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.S7Net
{
    /// <summary>注册西门子 S7 的 XML 类型。应用加载时使用模块名 S7Net。</summary>
    public class S7Installer : Installer
    {
        static S7Installer()
        {
            // 注册S7Array类型
            Installer.ExtraXmlTypes.Add(typeof(S7Array<bool>));
            Installer.ExtraXmlTypes.Add(typeof(S7Array<byte>));
            Installer.ExtraXmlTypes.Add(typeof(S7Array<short>));
            Installer.ExtraXmlTypes.Add(typeof(S7Array<ushort>));
            Installer.ExtraXmlTypes.Add(typeof(S7Array<int>));
            Installer.ExtraXmlTypes.Add(typeof(S7Array<uint>));
            Installer.ExtraXmlTypes.Add(typeof(S7Array<float>));
            Installer.ExtraXmlTypes.Add(typeof(S7Array<double>));

            // 注册S7Item类型
            Installer.ExtraXmlTypes.Add(typeof(S7Item<bool>));
            Installer.ExtraXmlTypes.Add(typeof(S7Item<byte>));
            Installer.ExtraXmlTypes.Add(typeof(S7Item<short>));
            Installer.ExtraXmlTypes.Add(typeof(S7Item<ushort>));
            Installer.ExtraXmlTypes.Add(typeof(S7Item<int>));
            Installer.ExtraXmlTypes.Add(typeof(S7Item<uint>));
            Installer.ExtraXmlTypes.Add(typeof(S7Item<float>));
            Installer.ExtraXmlTypes.Add(typeof(S7Item<double>));
            Installer.ExtraXmlTypes.Add(typeof(S7Item<string>));

            // 注册连接信息类型
            Installer.ExtraXmlTypes.Add(typeof(S7ConnectInfo));
        }
    }
}