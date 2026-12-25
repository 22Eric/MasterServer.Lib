using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    /// <summary>在寄存器与有符号 32 位整数之间转换。</summary>
    public class IntConvert : IDataConverter
    {
        /// <summary>将有符号 32 位整数编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">输出缓冲区的寄存器数量，至少为 2。</param>
        /// <returns>可供写入的寄存器数组。</returns>
        public ushort[] GetBuff(object obj, int length)
        {
            int val = (int)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            // 使用默认的小端字节序
            ModbusConvert.SetInt(buff, 0, val, false);
            return buff;
        }

        /// <summary>将有符号 32 位整数编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">输出缓冲区的寄存器数量，至少为 2。</param>
        /// <param name="endian">转换使用的数据顺序，默认小端。</param>
        /// <returns>可供写入的寄存器数组。</returns>
        public ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            int val = (int)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            ModbusConvert.SetInt(buff, 0, val, reverse);
            return buff;
        }

        /// <summary>【兼容】查询寄存器宽度。通过转换器接口调用时请用 GetLength。</summary>
        /// <returns>每个值占用的寄存器数。</returns>
        public ushort GetDataLength()
        {
            return 2;
        }

        /// <summary>查询每个值占用的寄存器数。</summary>
        /// <returns>每个值占用 2 个寄存器。</returns>
        public ushort GetLength()
        {
            return 2;
        }

        /// <summary>从寄存器起始位置解码有符号 32 位整数。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">保留参数，实际读取固定的 2 个寄存器。</param>
        /// <param name="endian">转换使用的数据顺序，默认小端。</param>
        /// <returns>解码得到的有符号 32 位整数。</returns>
        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            return ModbusConvert.GetInt(buff, 0, reverse);
        }

        /// <summary>将输入值转换为有符号 32 位整数。</summary>
        /// <param name="val">要转换的原始值。</param>
        /// <returns>转换后的有符号 32 位整数。</returns>
        public object ConvertValue(object val)
        {
            return Convert.ToInt32(val);
        }

        /// <summary>检查此转换器是否支持指定的 .NET 类型。</summary>
        /// <param name="t">需要匹配的 .NET 类型。</param>
        /// <returns>可以处理此类型时返回 true。</returns>
        public bool TypeMatch(Type t)
        {
            return t == typeof(int);
        }
    }
}