using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    public class UShortConvert : IDataConverter
    {
        public ushort[] GetBuff(object obj, int length)
        {
            ushort val = (ushort)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            ModbusConvert.SetUShort(buff, 0, val);
            return buff;
        }

        public ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            ushort val = (ushort)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            // 16位及以下的数据类型，大小端处理方式相同
            ModbusConvert.SetUShort(buff, 0, val);
            return buff;
        }

        public ushort GetLength()
        {
            return 1;
        }

        public object GetValue(ushort[] buff, int? length)
        {
            return ModbusConvert.GetUShort(buff, 0);
        }

        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            // 16位及以下的数据类型，大小端处理方式相同
            return ModbusConvert.GetUShort(buff, 0);
        }

        public object ConvertValue(object val)
        {
            return Convert.ToUInt16((ushort)val);
        }

        public bool TypeMatch(Type t)
        {
            return t == typeof(ushort);
        }
    }
}