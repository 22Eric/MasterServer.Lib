using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    public class ShortConvert : IDataConverter
    {
        public ushort[] GetBuff(object obj, int length)
        {
            short val = (short)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            ModbusConvert.SetShort(buff, 0, val);
            return buff;
        }

        public ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            short val = (short)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            // 16位及以下的数据类型，大小端处理方式相同
            ModbusConvert.SetShort(buff, 0, val);
            return buff;
        }

        public ushort GetLength()
        {
            return 1;
        }

        public object GetValue(ushort[] buff, int? length)
        {
            return ModbusConvert.GetShort(buff, 0);
        }

        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            // 16位及以下的数据类型，大小端处理方式相同
            return ModbusConvert.GetShort(buff, 0);
        }

        public object ConvertValue(object val)
        {
            return Convert.ToInt16((short)val);
        }

        public bool TypeMatch(Type t)
        {
            return t == typeof(short);
        }
    }
}