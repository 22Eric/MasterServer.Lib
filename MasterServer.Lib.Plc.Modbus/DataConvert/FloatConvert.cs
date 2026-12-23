using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    public class FloatConvert : IDataConverter
    {
        public ushort[] GetBuff(object obj, int length)
        {
            float val = (float)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            // 使用默认的小端字节序
            ModbusConvert.SetReal(buff, 0, val, false);
            return buff;
        }

        public ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            float val = (float)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            ModbusConvert.SetReal(buff, 0, val, reverse);
            return buff;
        }

        public ushort GetDataLength()
        {
            return 2;
        }

        public ushort GetLength()
        {
            return 2;
        }

        public object GetValue(ushort[] buff, int? length)
        {
            // 使用默认的小端字节序
            return ModbusConvert.GetReal(buff, 0, false);
        }

        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            return ModbusConvert.GetReal(buff, 0, reverse);
        }

        public object ConvertValue(object val)
        {
            return Convert.ToSingle(val);
        }

        public bool TypeMatch(Type t)
        {
            return t == typeof(float);
        }
    }
}