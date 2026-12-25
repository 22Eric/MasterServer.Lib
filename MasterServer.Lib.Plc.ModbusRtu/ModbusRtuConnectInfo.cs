using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.Modbus.Api;
using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.ModbusRtu
{
    [UseModbusConnector(typeof(ModbusRtuConnector))]
    public class ModbusRtuConnectInfo : BaseModbusConnectInfo
    {
        /// <summary>
        /// com口名称
        /// </summary>
        [XmlElement]
        public string PortName { get; set; }

        /// <summary>
        /// 波特率
        /// </summary>
        [XmlElement]
        public int BaudRate { get; set; }

        /// <summary>
        /// The number of data bits. This is checked that the driver supports the data bits
        /// provided. The special type 16X is not supported.
        /// </summary>
        [XmlElement]
        public int DataBits { get; set; } = 8;

        /// <summary>
        /// 机构校验
        /// None, Odd, Even,Mark, Space
        /// </summary>
        [XmlElement]
        public string Parity { get; set; }

        /// <summary>
        /// 停止位:表示一个数据帧的结束
        /// One,One5,Two
        /// 1 位停止位：最常见的配置。
        /// 1.5 位停止位：较少使用，通常用于某些特定的硬件设备。
        /// 2 位停止位：在某些通信协议中使用，以提供更长的间隔时间。
        /// </summary>
        [XmlElement]
        public string StopBits { get; set; }

        internal override void ValidateSettings(PlcValidation checks, string path)
        {
            if (TimeOut > int.MaxValue) checks.Add(path + ".TimeOut", "超时毫秒数超过 Int32 范围。");
            if (!Enum.IsDefined(typeof(ModbusEndian), Endian)) checks.Add(path + ".Endian", "无效的字节序。");
            ModbusRtuConnector.Settings(this, (field, error) => checks.Add(path + "." + field, error.Message));
        }

        public override bool IsConnected()
        {
            var connector = ModbusRtuConnector.Instance;
            return connector.Connected(this);
        }
    }
}
