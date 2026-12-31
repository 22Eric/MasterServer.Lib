using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.Modbus.Api
{
    /// <summary>Modbus 转换器使用的字节或寄存器顺序。</summary>
    public enum ModbusEndian
    {
        /// <summary>小端模式，XML 中填写 0。</summary>
        [XmlEnum("0")]
        LittleEndian = 0,

        /// <summary>大端模式，XML 中填写 1。</summary>
        [XmlEnum("1")]
        BigEndian = 1
    }

    /// <summary>Modbus TCP 和 RTU 共用的站号及数据转换参数。</summary>
    public abstract class BaseModbusConnectInfo : ConnectInfo
    {
        // 自定义连接和旧版 RTU 驱动也需要隔离站号及寄存器顺序。
        internal override object ReadbackEndpoint => (Address, SlaveId, Endian);

        /// <summary>十进制从站地址，TCP 接受 0 至 255，RTU 接受 1 至 247。</summary>
        [XmlElement]
        public string SlaveId { get; set; }

        /// <summary>数据转换顺序，默认 LittleEndian。请与设备寄存器布局核对。</summary>
        [XmlElement]
        public ModbusEndian Endian { get; set; } = ModbusEndian.LittleEndian;
    }

    /// <summary>【高级】为自定义 Modbus 连接配置指定连接器类型。</summary>
    public class UseModbusConnectorAttribute : Attribute
    {
        private Type _connectorType;

        /// <summary>指定提供共享实例的连接器类型。</summary>
        /// <param name="connectorType">实现 IModbusConnector 并公开静态 Instance 属性的类型。</param>
        public UseModbusConnectorAttribute(Type connectorType)
        {
            _connectorType = connectorType;
        }

        /// <summary>用于获取公共静态 Instance 属性的连接器类型。</summary>
        public Type ConnectorType
        { get { return _connectorType; } }
    }
}
