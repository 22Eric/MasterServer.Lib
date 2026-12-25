using McpXLib.Enums;
using System;
using System.ComponentModel;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.Mc
{
    /// <summary>
    /// MC协议连接信息
    /// </summary>
    public class McConnectInfo : ConnectInfo
    {
        /// <summary>
        /// 端口号
        /// </summary>
        [XmlElement]
        public int Port { get; set; } = 6000;

        /// <summary>
        /// McpX 帧类型，支持 E3 或 E4。
        /// </summary>
        [XmlElement]
        public string RequestFrame { get; set; }

        /// <summary>
        /// 是否使用 ASCII 编码帧。
        /// </summary>
        [XmlElement]
        public bool IsAscii { get; set; } = false;

        /// <summary>
        /// 是否使用 UDP 传输。
        /// </summary>
        [XmlElement]
        public bool IsUdp { get; set; } = false;

        /// <summary>
        /// PLC 远程口令，可选。
        /// </summary>
        [XmlElement]
        public string Password { get; set; }

        /// <summary>返回规范化的 MC 帧名称 E3 或 E4，不修改原始 XML 配置。</summary>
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

        /// <summary>兼容旧代码。仅需帧名称时请使用 GetRequestFrameName。</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public RequestFrame ResolveRequestFrame() => GetRequestFrameName() == "E4"
            ? McpXLib.Enums.RequestFrame.E4
            : McpXLib.Enums.RequestFrame.E3;

        public ushort ResolveTimeoutMilliseconds()
        {
            if (TimeOut == 0)
            {
                return 5000;
            }

            return TimeOut > ushort.MaxValue ? ushort.MaxValue : (ushort)TimeOut;
        }

        internal override void ValidateSettings(PlcValidation checks, string path)
        {
            checks.CheckNetwork(this, Port, path);
            try { GetRequestFrameName(); }
            catch (NotSupportedException error) { checks.Add(path + ".RequestFrame", error.Message); }
        }

        /// <summary>
        /// 是否已连接
        /// </summary>
        /// <returns></returns>
        public override bool IsConnected()
        {
            var connector = McConnector.Instance;
            return connector.Connected(this);
        }
    }
}