using S7.Net;
using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.S7Net
{
    /// <summary>西门子 S7 连接参数，需与设备的 CPU、机架号和槽号匹配。</summary>
    public class S7ConnectInfo : ConnectInfo
    {
        /// <summary>S7 CPU 型号，默认 S71200。</summary>
        [XmlElement]
        public CpuType CpuType { get; set; } = CpuType.S71200;

        /// <summary>S7 通信端口，默认 102。</summary>
        [XmlElement]
        public int Port { get; set; } = 102;

        /// <summary>CPU 所在机架号，默认 0。</summary>
        [XmlElement]
        public short Rack { get; set; } = 0;

        /// <summary>CPU 所在槽号，默认 1。</summary>
        [XmlElement]
        public short Slot { get; set; } = 1;

        internal override object ReadbackEndpoint => (Address, Port, CpuType, Rack, Slot);

        internal override void ValidateSettings(PlcValidation checks, string path)
        {
            checks.CheckNetwork(this, Port, path);
            if (TimeOut > int.MaxValue) checks.Add(path + ".TimeOut", "超时毫秒数超过 Int32 范围。");
            if (Rack < 0) checks.Add(path + ".Rack", "机架号不能为负。");
            if (Slot < 0) checks.Add(path + ".Slot", "槽号不能为负。");
            if (!System.Enum.IsDefined(typeof(CpuType), CpuType)) checks.Add(path + ".CpuType", "未知 CPU 类型。");
        }

        /// <summary>检查当前会话状态，实际可用性以读取结果为准。</summary>
        /// <returns>会话报告已连接时返回 true。</returns>
        public override bool IsConnected()
        {
            var connector = S7Connector.Instance;
            return connector.Connected(this);
        }
    }
}
