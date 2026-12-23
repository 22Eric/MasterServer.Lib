using System;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    public class StringConvert : IDataConverter
    {
        public ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            if (length <= 0) throw new ArgumentOutOfRangeException(nameof(length));
            string value = obj?.ToString() ?? throw new ArgumentNullException(nameof(obj));
            if (Encoding.UTF8.GetByteCount(value) > 2L * length)
                throw new ArgumentException("UTF-8 字符串超出配置的寄存器容量。", nameof(obj));
            // 固定宽度写入，清除旧长字符串的尾部。
            ushort[] buff = new ushort[length];
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            ModbusConvert.SetString(buff, 0, value, reverse);
            return buff;
        }

        public ushort GetLength()
        {
            return 0;
        }

        public object GetValue(ushort[] buff, int? length)
        {
            // a使用默认的小端字节序
            return ModbusConvert.GetString(buff, 0, length.Value, false);
        }

        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            return ModbusConvert.GetString(buff, 0, length.Value, reverse);
        }

        public object ConvertValue(object val)
        {
            return Convert.ToString(val);
        }

        public bool TypeMatch(Type t)
        {
            return t == typeof(string);
        }
    }
}