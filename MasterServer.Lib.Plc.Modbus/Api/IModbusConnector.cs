using NModbus;
using NModbus.Device;
using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.Api
{
    public interface IModbusConnector
    {
        /// <summary>
        /// 连接
        /// </summary>
        /// <param name="conn"></param>
        /// <returns></returns>
        bool Connected(BaseModbusConnectInfo conn);

        /// <summary>
        /// 连接
        /// </summary>
        /// <param name="conn"></param>
        /// <returns></returns>
        IModbusMaster Connect(BaseModbusConnectInfo conn);
    }
}