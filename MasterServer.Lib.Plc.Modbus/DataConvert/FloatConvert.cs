using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    /// <summary>在寄存器与单精度浮点数之间转换。</summary>
    public class FloatConvert : IDataConverter
    {
        /// <summary>将单精度浮点数编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">输出缓冲区的寄存器数量，至少为 2。</param>
        /// <returns>可供写入的寄存器数组。</returns>
        public ushort[] GetBuff(object obj, int length)
        {
            float val = (float)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            // 使用默认的小端字节序
            ModbusConvert.SetReal(buff, 0, val, false);
            return buff;
        }

        /// <summary>将单精度浮点数编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">输出缓冲区的寄存器数量，至少为 2。</param>
        /// <param name="endian">转换使用的数据顺序，默认小端。</param>
        /// <returns>可供写入的寄存器数组。</returns>
        public ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            float val = (float)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            ModbusConvert.SetReal(buff, 0, val, reverse);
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

        /// <summary>从寄存器起始位置解码单精度浮点数。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">保留参数，实际读取固定的 2 个寄存器。</param>
        /// <returns>解码得到的单精度浮点数。</returns>
        public object GetValue(ushort[] buff, int? length)
        {
            // 使用默认的小端字节序
            return ModbusConvert.GetReal(buff, 0, false);
        }

        /// <summary>从寄存器起始位置解码单精度浮点数。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">保留参数，实际读取固定的 2 个寄存器。</param>
        /// <param name="endian">转换使用的数据顺序，默认小端。</param>
        /// <returns>解码得到的单精度浮点数。</returns>
        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            return ModbusConvert.GetReal(buff, 0, reverse);
        }

        /// <summary>将输入值转换为单精度浮点数。</summary>
        /// <param name="val">要转换的原始值。</param>
        /// <returns>转换后的单精度浮点数。</returns>
        public object ConvertValue(object val)
        {
            return Convert.ToSingle(val);
        }

        /// <summary>检查此转换器是否支持指定的 .NET 类型。</summary>
        /// <param name="t">需要匹配的 .NET 类型。</param>
        /// <returns>可以处理此类型时返回 true。</returns>
        public bool TypeMatch(Type t)
        {
            return t == typeof(float);
        }
    }
}