using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    /// <summary>在寄存器与布尔值之间转换。</summary>
    public class BoolConvert : IDataConverter
    {
        /// <summary>将布尔值编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">输出缓冲区的寄存器数量，至少为 1。</param>
        /// <returns>可供写入的寄存器数组。</returns>
        public ushort[] GetBuff(object obj, int length)
        {
            bool val = (bool)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            ModbusConvert.SetBool(buff, 0, val);
            return buff;
        }

        /// <summary>将布尔值编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">输出缓冲区的寄存器数量，至少为 1。</param>
        /// <param name="endian">此重载保留该参数，不影响转换结果。</param>
        /// <returns>可供写入的寄存器数组。</returns>
        public ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            bool val = (bool)this.ConvertValue(obj);
            ushort[] buff = new ushort[length];
            //bool reverse = endian == Api.ModbusEndian.BigEndian;
            ModbusConvert.SetBool(buff, 0, val);
            return buff;
        }

        /// <summary>【兼容】查询寄存器宽度。通过转换器接口调用时请用 GetLength。</summary>
        /// <returns>每个值占用的寄存器数。</returns>
        public ushort GetDataLength()
        {
            return 1;
        }

        /// <summary>查询每个值占用的寄存器数。</summary>
        /// <returns>每个值占用 1 个寄存器。</returns>
        public ushort GetLength()
        {
            return 1;
        }

        /// <summary>从寄存器起始位置解码布尔值。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">保留参数，实际读取固定的 1 个寄存器。</param>
        /// <returns>解码得到的布尔值。</returns>
        public object GetValue(ushort[] buff, int? length)
        {
            return ModbusConvert.GetBools(buff, 0, 1)[0];
        }

        /// <summary>从寄存器起始位置解码布尔值。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">保留参数，实际读取固定的 1 个寄存器。</param>
        /// <param name="endian">转换使用的数据顺序，默认小端。</param>
        /// <returns>解码得到的布尔值。</returns>
        public object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian)
        {
            bool reverse = endian == Api.ModbusEndian.BigEndian;
            return ModbusConvert.GetBools(buff, 0, 1, reverse)[0];
        }

        /// <summary>将输入值转换为布尔值。</summary>
        /// <param name="val">要转换的原始值。</param>
        /// <returns>转换后的布尔值。</returns>
        public object ConvertValue(object val)
        {
            return Convert.ToBoolean(val);
        }

        /// <summary>检查此转换器是否支持指定的 .NET 类型。</summary>
        /// <param name="t">需要匹配的 .NET 类型。</param>
        /// <returns>可以处理此类型时返回 true。</returns>
        public bool TypeMatch(Type t)
        {
            return t == typeof(bool);
        }
    }
}