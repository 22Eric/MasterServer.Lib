using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc
{
    /// <summary>
    /// plc 设备连接信息
    /// </summary>
    public abstract class ConnectInfo
    {
        internal ConnectionSession Session { get; } = new ConnectionSession();

        /// <summary>等当前读写完成后关闭会话并清除重试等待，下次访问时重新连接。</summary>
        public void Disconnect() => Session.Disconnect();

        internal virtual void ValidateSettings(PlcValidation checks, string path) { }

        internal int TimeoutMilliseconds => TimeOut == 0 ? 5000 : checked((int)TimeOut);

        /// <summary>
        /// 链接ID
        /// </summary>
        [XmlElement]
        public string Id { get; set; }

        /// <summary>
        /// 地址
        /// </summary>
        [XmlElement]
        public string Address { get; set; }

        /// <summary>
        /// 超时时间
        /// </summary>
        [XmlElement]
        public uint TimeOut { get; set; } = 5000;

        /// <summary>
        /// 连接失败后多少秒后再重连
        /// </summary>
        [XmlElement]
        public double ReConnectSeconds { get; set; } = 1;

        /// <summary>
        /// 是否已连接
        /// </summary>
        /// <returns></returns>
        public abstract bool IsConnected();
    }
}
