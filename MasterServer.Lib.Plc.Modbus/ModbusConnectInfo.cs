using MasterServer.Lib.Plc.Modbus.Api;
using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.Modbus
{
    /// <summary>Modbus TCP 连接参数，请同时配置 IP 地址、端口和从站号。</summary>
    [UseModbusConnector(typeof(ModbusConnector))]
    public class ModbusConnectInfo : BaseModbusConnectInfo
    {
        /// <summary>设备 TCP 端口（常用 502），必须显式填写 1 至 65535 之间的值。</summary>
        [XmlElement]
        public int Port { get; set; }

        internal override object ReadbackEndpoint => (Address, Port, SlaveId, Endian);

        internal override void ValidateSettings(PlcValidation checks, string path)
        {
            checks.CheckNetwork(this, Port, path);
            if (TimeOut > int.MaxValue) checks.Add(path + ".TimeOut", "超时毫秒数超过 Int32 范围。");
            if (!string.IsNullOrWhiteSpace(Address) && !System.Net.IPAddress.TryParse(Address, out _))
                checks.Add(path + ".Address", "Modbus TCP 需要 IP 地址。");
            if (!byte.TryParse(SlaveId, out _)) checks.Add(path + ".SlaveId", "站号应为 0 至 255。");
            if (!Enum.IsDefined(typeof(ModbusEndian), Endian)) checks.Add(path + ".Endian", "无效的字节序。");
        }

        /// <summary>检查当前会话状态，实际可用性以读取结果为准。</summary>
        /// <returns>会话报告已连接时返回 true。</returns>
        public override bool IsConnected()
        {
            var connector = ModbusConnector.Instance;
            return connector.Connected(this);
        }
    }
}
