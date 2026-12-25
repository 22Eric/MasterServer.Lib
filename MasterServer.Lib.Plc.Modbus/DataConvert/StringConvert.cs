using System;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    /// <summary>在寄存器与 UTF-8 字符串之间转换。</summary>
    public class StringConvert : IDataConverter
    {
        /// <summary>将 UTF-8 字符串编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">寄存器数量，每个寄存器容纳两个 UTF-8 字节。</param>
        /// <param name="endian">转换使用的数据顺序，默认小端。</param>
        /// <returns>可供写入的寄存器数组。</returns>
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

        /// <summary>查询每个值占用的寄存器数。</summary>
        /// <returns>返回零。请使用点位的 Length 指定寄存器数量。</returns>
        public ushort GetLength()
        {
            return 0;
        }

        /// <summary>从寄存器起始位置解码 UTF-8 字符串。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">寄存器数量，每个寄存器容纳两个 UTF-8 字节。</param>
        /// <returns>解码得到的 UTF-8 字符串。</returns>
        public object GetValue(ushort[] buff, int? length)
        {
            // a使用默认的小端字节序
            return ModbusConvert.GetString(buff, 0, length.Value, false);
        }

        /// <summary>从寄存器起始位置解码 UTF-8 字符串。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">寄存器数量，每个寄存器容纳两个 UTF-8 字节。</param>
        /// <param name="endian">转换使用的数据顺序，默认小端。</param>
        /// <returns>解码得到的 UTF-8 字符串。</returns>
        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            return ModbusConvert.GetString(buff, 0, length.Value, reverse);
        }

        /// <summary>将输入值转换为 UTF-8 字符串。</summary>
        /// <param name="val">要转换的原始值。</param>
        /// <returns>转换后的 UTF-8 字符串。</returns>
        public object ConvertValue(object val)
        {
            return Convert.ToString(val);
        }

        /// <summary>检查此转换器是否支持指定的 .NET 类型。</summary>
        /// <param name="t">需要匹配的 .NET 类型。</param>
        /// <returns>可以处理此类型时返回 true。</returns>
        public bool TypeMatch(Type t)
        {
            return t == typeof(string);
        }
    }
}