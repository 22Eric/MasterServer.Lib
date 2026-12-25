using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc
{
    /// <summary>设备连接参数和会话。多个点位可复用同一连接对象。</summary>
    public abstract class ConnectInfo
    {
        internal ConnectionSession Session { get; } = new ConnectionSession();

        /// <summary>等在途读写完成后关闭会话并重置重试等待，下次访问时重新连接。</summary>
        public void Disconnect() => Session.Disconnect();

        internal virtual void ValidateSettings(PlcValidation checks, string path) { }

        internal int TimeoutMilliseconds => TimeOut == 0 ? 5000 : checked((int)TimeOut);

        /// <summary>连接标识，须与点位的 ConnectionId 大小写一致。</summary>
        [XmlElement]
        public string Id { get; set; }

        /// <summary>设备网络地址。Modbus TCP 请填写 IP，串口请设置 PortName。</summary>
        [XmlElement]
        public string Address { get; set; }

        /// <summary>通信超时毫秒数。零按 5000 毫秒处理，MC 上限为 65535。</summary>
        [XmlElement]
        public uint TimeOut { get; set; } = 5000;

        /// <summary>连接失败后的重试等待秒数，默认一秒。零表示不等待。</summary>
        [XmlElement]
        public double ReConnectSeconds { get; set; } = 1;

        /// <summary>检查当前会话状态，不发起业务读取。</summary>
        /// <returns>会话报告已连接时返回 true，实际通信以读取结果为准。</returns>
        public abstract bool IsConnected();
    }
}
