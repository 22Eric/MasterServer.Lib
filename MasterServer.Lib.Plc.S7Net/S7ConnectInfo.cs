using S7.Net;
using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.S7Net
{
    /// <summary>
    /// 西门子plc连接信息
    /// </summary>
    public class S7ConnectInfo : ConnectInfo
    {
        /// <summary>
        /// 设备类型
        /// </summary>
        [XmlElement]
        public CpuType CpuType { get; set; } = CpuType.S71200;

        /// <summary>
        /// 端口号，默认102
        /// </summary>
        [XmlElement]
        public int Port { get; set; } = 102;

        /// <summary>
        /// Rack编号
        /// </summary>
        [XmlElement]
        public short Rack { get; set; } = 0;

        /// <summary>
        /// Slot编号
        /// </summary>
        [XmlElement]
        public short Slot { get; set; } = 1;

        /// <summary>
        /// 是否已连接
        /// </summary>
        /// <returns></returns>
        public override bool IsConnected()
        {
            var connector = S7Connector.Instance;
            return connector.Connected(this);
        }
    }
}