using NModbus;
using NModbus.Device;
using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.Api
{
    /// <summary>【高级】Modbus 连接器扩展接口，普通读写请直接使用点位或数组。</summary>
    public interface IModbusConnector
    {
        /// <summary>检查指定 Modbus 会话是否已连接。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        /// <returns>连接器报告的当前状态。</returns>
        bool Connected(BaseModbusConnectInfo conn);

        /// <summary>获取用于通信的 Modbus 主站实例。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        /// <returns>由连接器管理的主站对象。</returns>
        IModbusMaster Connect(BaseModbusConnectInfo conn);
    }
}