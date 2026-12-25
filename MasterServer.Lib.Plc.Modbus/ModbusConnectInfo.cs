using MasterServer.Lib.Plc.Modbus.Api;
using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.Modbus
{
    [UseModbusConnector(typeof(ModbusConnector))]
    public class ModbusConnectInfo : BaseModbusConnectInfo
    {
        /// <summary>
        /// 端口
        /// </summary>
        [XmlElement]
        public int Port { get; set; }

        internal override void ValidateSettings(PlcValidation checks, string path)
        {
            checks.CheckNetwork(this, Port, path);
            if (TimeOut > int.MaxValue) checks.Add(path + ".TimeOut", "超时毫秒数超过 Int32 范围。");
            if (!string.IsNullOrWhiteSpace(Address) && !System.Net.IPAddress.TryParse(Address, out _))
                checks.Add(path + ".Address", "Modbus TCP 需要 IP 地址。");
            if (!byte.TryParse(SlaveId, out _)) checks.Add(path + ".SlaveId", "站号应为 0 至 255。");
            if (!Enum.IsDefined(typeof(ModbusEndian), Endian)) checks.Add(path + ".Endian", "无效的字节序。");
        }

        public override bool IsConnected()
        {
            var connector = ModbusConnector.Instance;
            return connector.Connected(this);
        }
    }
}