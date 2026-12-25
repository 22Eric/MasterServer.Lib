using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.Api
{
    /// <summary>【高级】按连接配置上的特性选择 Modbus 连接器。</summary>
    public class ModbusConnectorFactory
    {
        /// <summary>查找配置指定的连接器，未声明特性时采用 TCP 连接器。</summary>
        /// <param name="connectInfo">显式指定的匹配协议的设备连接。</param>
        /// <returns>连接器的共享实例，未提供 Instance 属性时可能为 null。</returns>
        public static IModbusConnector GetConnector(BaseModbusConnectInfo connectInfo)
        {
            UseModbusConnectorAttribute attr = connectInfo.GetType().GetCustomAttribute<UseModbusConnectorAttribute>();
            if (attr == null)
            {
                return ModbusConnector.Instance;
            }
            Type tp = attr.ConnectorType;

            object obj = (object)tp.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);

            return (IModbusConnector)obj;
        }
    }

    
}
