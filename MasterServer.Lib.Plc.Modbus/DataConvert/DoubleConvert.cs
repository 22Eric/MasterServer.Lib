using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    /// <summary>在寄存器与双精度浮点数之间转换。</summary>
    public class DoubleConvert : IDataConverter
    {
        /// <summary>将双精度浮点数编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">输出缓冲区的寄存器数量，至少为 4。</param>
        /// <returns>可供写入的寄存器数组。</returns>
        public ushort[] GetBuff(object obj, int length)
        {
            double val = (double)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            // 使用默认的小端字节序
            ModbusConvert.SetDouble(buff, 0, val, false);
            return buff;
        }

        /// <summary>将双精度浮点数编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">输出缓冲区的寄存器数量，至少为 4。</param>
        /// <param name="endian">转换使用的数据顺序，默认小端。</param>
        /// <returns>可供写入的寄存器数组。</returns>
        public ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            double val = (double)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            ModbusConvert.SetDouble(buff, 0, val, reverse);
            return buff;
        }

        /// <summary>查询每个值占用的寄存器数。</summary>
        /// <returns>每个值占用 4 个寄存器。</returns>
        public ushort GetLength()
        {
            return 4;
        }

        /// <summary>从寄存器起始位置解码双精度浮点数。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">保留参数，实际读取固定的 4 个寄存器。</param>
        /// <returns>解码得到的双精度浮点数。</returns>
        public object GetValue(ushort[] buff, int? length)
        {
            // 使用默认的小端字节序
            return ModbusConvert.GetDouble(buff, 0, false);
        }

        /// <summary>从寄存器起始位置解码双精度浮点数。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">保留参数，实际读取固定的 4 个寄存器。</param>
        /// <param name="endian">转换使用的数据顺序，默认小端。</param>
        /// <returns>解码得到的双精度浮点数。</returns>
        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            return ModbusConvert.GetDouble(buff, 0, reverse);
        }

        /// <summary>检查此转换器是否支持指定的 .NET 类型。</summary>
        /// <param name="t">需要匹配的 .NET 类型。</param>
        /// <returns>可以处理此类型时返回 true。</returns>
        public bool TypeMatch(Type t)
        {
            return t == typeof(double);
        }

        /// <summary>将输入值转换为双精度浮点数。</summary>
        /// <param name="val">要转换的原始值。</param>
        /// <returns>转换后的双精度浮点数。</returns>
        public object ConvertValue(object val)
        {
            return Convert.ToDouble(val);
        }
    }
}