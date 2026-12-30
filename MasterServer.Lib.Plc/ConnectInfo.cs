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

        // 连接实例可在停止后重新配置。读回必须仍指向写入时的设备。
        internal virtual object ReadbackEndpoint => Address;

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
        /// 启用后，同一连接的分段读取和手动读写按入队顺序执行。可用 <see cref="MaxPollingGroupLength"/> 下调合并上限。
        /// 多点订阅建议先确认设备可读范围和单次读取上限，再按连接开启。共享段失败时该段均报告失败并保留缓存。
        /// 每轮读取和同步通知结束后才等待指定间隔。修改地址、连接或此选项前应先停止轮询，再重新启动。
        /// </summary>
        [XmlElement, System.ComponentModel.DefaultValue(false)]
        public bool AutoGroupPolling
        {
            get => Session.QueueOperations;
            set => Session.QueueOperations = value;
        }

        /// <summary>
        /// 本连接自动合并读取的最大长度，零表示沿用驱动上限，设置更大的值不会提高驱动上限。
        /// Modbus 按保持寄存器或线圈数，S7 按字节数，MC 按字或位数。多字类型按完整元素计算。
        /// 仅在启用 <see cref="AutoGroupPolling"/> 时生效。单个节点超长时仍独立读取，不会自动拆分数组。
        /// 修改前请停止轮询，并确认单个数组本身符合设备限制。
        /// </summary>
        [XmlElement, System.ComponentModel.DefaultValue(typeof(ushort), "0")]
        public ushort MaxPollingGroupLength { get; set; }

        internal int GroupLength(int driverLimit) =>
            MaxPollingGroupLength == 0 ? driverLimit : Math.Min(driverLimit, (int)MaxPollingGroupLength);

        /// <summary>检查当前会话状态，不发起业务读取。</summary>
        /// <returns>会话报告已连接时返回 true，实际通信以读取结果为准。</returns>
        public abstract bool IsConnected();
    }
}
