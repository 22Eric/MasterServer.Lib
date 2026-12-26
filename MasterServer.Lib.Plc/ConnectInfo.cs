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
        internal Dictionary<TimeSpan, PollingGroup> Groups { get; } = new Dictionary<TimeSpan, PollingGroup>();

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

        /// <summary>
        /// 启用内置驱动的自动分组轮询，默认关闭。相同周期的兼容连续点位和数组可共享读取。
        /// 多点订阅建议先确认设备可读范围和单次读取上限，再按连接开启。共享段失败时该段均报告失败并保留缓存。
        /// 每轮读取和同步通知结束后才等待指定间隔。修改地址、连接或此选项前应先停止轮询，再重新启动。
        /// </summary>
        [XmlElement, System.ComponentModel.DefaultValue(false)]
        public bool AutoGroupPolling { get; set; }

        /// <summary>检查当前会话状态，不发起业务读取。</summary>
        /// <returns>会话报告已连接时返回 true，实际通信以读取结果为准。</returns>
        public abstract bool IsConnected();
    }
}
