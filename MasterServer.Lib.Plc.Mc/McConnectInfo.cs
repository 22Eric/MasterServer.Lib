using McpXLib.Enums;
using System;
using System.ComponentModel;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.Mc
{
    /// <summary>三菱 MC 会话参数，默认使用 TCP 和二进制 3E 帧。</summary>
    public class McConnectInfo : ConnectInfo
    {
        /// <summary>设备监听端口，默认 6000。</summary>
        [XmlElement]
        public int Port { get; set; } = 6000;

        /// <summary>请求帧名称，支持 3E、E3、4E 或 E4，留空采用 E3。</summary>
        [XmlElement]
        public string RequestFrame { get; set; }

        /// <summary>是否使用 ASCII 帧，默认使用二进制帧。</summary>
        [XmlElement]
        public bool IsAscii { get; set; } = false;

        /// <summary>是否使用 UDP，默认使用 TCP。</summary>
        [XmlElement]
        public bool IsUdp { get; set; } = false;

        /// <summary>设备远程口令，可选。请勿写入日志或提交至源码仓库。</summary>
        [XmlElement]
        public string Password { get; set; }

        /// <summary>【推荐】获取规范化的请求帧名称，不修改原配置。</summary>
        /// <returns>返回 E3 或 E4。未知帧类型会引发异常。</returns>
        public string GetRequestFrameName()
        {
            if (string.IsNullOrWhiteSpace(RequestFrame)) return "E3";
            switch (RequestFrame.Trim().ToUpperInvariant())
            {
                case "3E":
                case "E3": return "E3";
                case "4E":
                case "E4": return "E4";
                default: throw new NotSupportedException($"不支持的 MC 帧类型: {RequestFrame}");
            }
        }

        /// <summary>【兼容】获取 McpX 帧枚举。仅需帧名称时请使用 GetRequestFrameName。</summary>
        /// <returns>对应的 SDK 帧枚举。</returns>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public RequestFrame ResolveRequestFrame() => GetRequestFrameName() == "E4"
            ? McpXLib.Enums.RequestFrame.E4
            : McpXLib.Enums.RequestFrame.E3;

        /// <summary>将 TimeOut 换算为 MC 客户端可接受的超时值。</summary>
        /// <returns>毫秒数，零按 5000 处理，超过 65535 时取上限。</returns>
        public ushort ResolveTimeoutMilliseconds()
        {
            if (TimeOut == 0)
            {
                return 5000;
            }

            return TimeOut > ushort.MaxValue ? ushort.MaxValue : (ushort)TimeOut;
        }

        internal override object ReadbackEndpoint => (Address, Port, IsUdp, IsAscii, RequestFrame);

        internal override void ValidateSettings(PlcValidation checks, string path)
        {
            checks.CheckNetwork(this, Port, path);
            try { GetRequestFrameName(); }
            catch (NotSupportedException error) { checks.Add(path + ".RequestFrame", error.Message); }
        }

        /// <summary>检查当前会话状态，实际可用性以读取结果为准。</summary>
        /// <returns>会话报告已连接时返回 true。</returns>
        public override bool IsConnected()
        {
            var connector = McConnector.Instance;
            return connector.Connected(this);
        }
    }
}
