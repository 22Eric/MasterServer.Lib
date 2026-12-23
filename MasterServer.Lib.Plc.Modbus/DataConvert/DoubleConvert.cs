using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    public class DoubleConvert : IDataConverter
    {
        public ushort[] GetBuff(object obj, int length)
        {
            double val = (double)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            // 使用默认的小端字节序
            ModbusConvert.SetDouble(buff, 0, val, false);
            return buff;
        }

        public ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            double val = (double)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            ModbusConvert.SetDouble(buff, 0, val, reverse);
            return buff;
        }

        public ushort GetLength()
        {
            return 4;
        }

        public object GetValue(ushort[] buff, int? length)
        {
            // 使用默认的小端字节序
            return ModbusConvert.GetDouble(buff, 0, false);
        }

        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            return ModbusConvert.GetDouble(buff, 0, reverse);
        }

        public bool TypeMatch(Type t)
        {
            return t == typeof(double);
        }

        public object ConvertValue(object val)
        {
            return Convert.ToDouble(val);
        }
    }
}