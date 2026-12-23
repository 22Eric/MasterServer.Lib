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

        public override bool IsConnected()
        {
            var connector = ModbusConnector.Instance;
            return connector.Connected(this);
        }
    }
}