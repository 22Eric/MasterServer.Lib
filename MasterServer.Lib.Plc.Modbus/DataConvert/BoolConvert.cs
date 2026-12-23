using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    public class BoolConvert : IDataConverter
    {
        public ushort[] GetBuff(object obj, int length)
        {
            bool val = (bool)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            ModbusConvert.SetBool(buff, 0, val);
            return buff;
        }

        public ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            bool val = (bool)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            //bool reverse = endian == Api.ModbusEndian.BigEndian;
            ModbusConvert.SetBool(buff, 0, val);
            return buff;
        }

        public ushort GetDataLength()
        {
            return 1;
        }

        public ushort GetLength()
        {
            return 1;
        }

        public object GetValue(ushort[] buff, int? length)
        {
            return ModbusConvert.GetBools(buff, 0, 1)[0];
        }

        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            return ModbusConvert.GetBools(buff, 0, 1, reverse)[0];
        }

        public object ConvertValue(object val)
        {
            return Convert.ToBoolean(val);
        }

        public bool TypeMatch(Type t)
        {
            return t == typeof(bool);
        }
    }
}