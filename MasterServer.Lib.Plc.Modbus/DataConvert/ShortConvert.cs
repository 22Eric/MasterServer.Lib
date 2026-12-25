using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    /// <summary>在寄存器与有符号 16 位整数之间转换。</summary>
    public class ShortConvert : IDataConverter
    {
        /// <summary>将有符号 16 位整数编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">输出缓冲区的寄存器数量，至少为 1。</param>
        /// <returns>可供写入的寄存器数组。</returns>
        public ushort[] GetBuff(object obj, int length)
        {
            short val = (short)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            ModbusConvert.SetShort(buff, 0, val);
            return buff;
        }

        /// <summary>将有符号 16 位整数编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">输出缓冲区的寄存器数量，至少为 1。</param>
        /// <param name="endian">此重载保留该参数，不影响转换结果。</param>
        /// <returns>可供写入的寄存器数组。</returns>
        public ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            short val = (short)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            // 16位及以下的数据类型，大小端处理方式相同
            ModbusConvert.SetShort(buff, 0, val);
            return buff;
        }

        /// <summary>查询每个值占用的寄存器数。</summary>
        /// <returns>每个值占用 1 个寄存器。</returns>
        public ushort GetLength()
        {
            return 1;
        }

        /// <summary>从寄存器起始位置解码有符号 16 位整数。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">保留参数，实际读取固定的 1 个寄存器。</param>
        /// <returns>解码得到的有符号 16 位整数。</returns>
        public object GetValue(ushort[] buff, int? length)
        {
            return ModbusConvert.GetShort(buff, 0);
        }

        /// <summary>从寄存器起始位置解码有符号 16 位整数。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">保留参数，实际读取固定的 1 个寄存器。</param>
        /// <param name="endian">此重载保留该参数，不影响转换结果。</param>
        /// <returns>解码得到的有符号 16 位整数。</returns>
        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            // 16位及以下的数据类型，大小端处理方式相同
            return ModbusConvert.GetShort(buff, 0);
        }

        /// <summary>将输入值转换为有符号 16 位整数。</summary>
        /// <param name="val">要转换的原始值。</param>
        /// <returns>转换后的有符号 16 位整数。</returns>
        public object ConvertValue(object val)
        {
            return Convert.ToInt16((short)val);
        }

        /// <summary>检查此转换器是否支持指定的 .NET 类型。</summary>
        /// <param name="t">需要匹配的 .NET 类型。</param>
        /// <returns>可以处理此类型时返回 true。</returns>
        public bool TypeMatch(Type t)
        {
            return t == typeof(short);
        }
    }
}