using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.Modbus.Api
{
    /// <summary>
    /// 字节序枚举
    /// </summary>
    public enum ModbusEndian
    {
        /// <summary>
        /// 小端模式
        /// </summary>
        [XmlEnum("0")]
        LittleEndian = 0,

        /// <summary>
        /// 大端模式
        /// </summary>
        [XmlEnum("1")]
        BigEndian = 1
    }

    public abstract class BaseModbusConnectInfo : ConnectInfo
    {
        /// <summary>
        /// 从站地址
        /// </summary>
        [XmlElement]
        public string SlaveId { get; set; }

        /// <summary>
        /// 字节序，默认为小端
        /// </summary>
        [XmlElement]
        public ModbusEndian Endian { get; set; } = ModbusEndian.LittleEndian;
    }

    public class UseModbusConnectorAttribute : Attribute
    {
        private Type _connectorType;

        public UseModbusConnectorAttribute(Type connectorType)
        {
            _connectorType = connectorType;
        }

        public Type ConnectorType
        { get { return _connectorType; } }
    }
}