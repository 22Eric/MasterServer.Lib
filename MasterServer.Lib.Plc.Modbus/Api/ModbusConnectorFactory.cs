using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.Api
{
    public class ModbusConnectorFactory
    {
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
