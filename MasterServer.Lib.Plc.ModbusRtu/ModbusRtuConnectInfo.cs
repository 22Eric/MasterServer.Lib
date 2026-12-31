using MasterServer.Lib.Plc.Modbus;
using MasterServer.Lib.Plc.Modbus.Api;
using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.ModbusRtu
{
    /// <summary>Modbus RTU 串口连接参数，请同时填写 SlaveId 和串口设置。</summary>
    [UseModbusConnector(typeof(ModbusRtuConnector))]
    public class ModbusRtuConnectInfo : BaseModbusConnectInfo
    {
        /// <summary>串口名称，例如 COM3。应与操作系统中的设备名称一致。</summary>
        [XmlElement]
        public string PortName { get; set; }

        /// <summary>串口波特率，必须为正数并与从站一致。</summary>
        [XmlElement]
        public int BaudRate { get; set; }

        /// <summary>每帧数据位数，范围 5 至 8，默认 8。</summary>
        [XmlElement]
        public int DataBits { get; set; } = 8;

        /// <summary>校验方式，可填 None、Odd、Even、Mark 或 Space，默认 None。</summary>
        [XmlElement]
        public string Parity { get; set; }

        /// <summary>停止位，可填 One、One5 或 Two，默认 One。</summary>
        [XmlElement]
        public string StopBits { get; set; }

        internal override object ReadbackEndpoint => (base.ReadbackEndpoint, PortName);

        internal override void ValidateSettings(PlcValidation checks, string path)
        {
            if (TimeOut > int.MaxValue) checks.Add(path + ".TimeOut", "超时毫秒数超过 Int32 范围。");
            if (!Enum.IsDefined(typeof(ModbusEndian), Endian)) checks.Add(path + ".Endian", "无效的字节序。");
            ModbusRtuConnector.Settings(this, (field, error) => checks.Add(path + "." + field, error.Message));
        }

        /// <summary>检查当前会话状态，实际可用性以读取结果为准。</summary>
        /// <returns>会话报告已连接时返回 true。</returns>
        public override bool IsConnected()
        {
            var connector = ModbusRtuConnector.Instance;
            return connector.Connected(this);
        }
    }
}
