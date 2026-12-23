using McpXLib.Enums;
using System;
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

        public RequestFrame ResolveRequestFrame()
        {
            if (!string.IsNullOrWhiteSpace(RequestFrame))
            {
                var requestFrameText = RequestFrame.Trim().ToUpperInvariant();
                if (requestFrameText == "E3" || requestFrameText == "3E")
                {
                    return McpXLib.Enums.RequestFrame.E3;
                }

                if (requestFrameText == "E4" || requestFrameText == "4E")
                {
                    return McpXLib.Enums.RequestFrame.E4;
                }

                throw new NotSupportedException($"不支持的 MC 帧类型: {RequestFrame}");
            }
            return McpXLib.Enums.RequestFrame.E3;

        }

        public ushort ResolveTimeoutMilliseconds()
        {
            if (TimeOut == 0)
            {
                return 5000;
            }

            return TimeOut > ushort.MaxValue ? ushort.MaxValue : (ushort)TimeOut;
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