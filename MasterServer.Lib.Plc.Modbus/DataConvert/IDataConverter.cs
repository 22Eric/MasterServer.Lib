using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    /// <summary>在寄存器与目标类型的值之间转换。</summary>
    public interface IDataConverter
    {
        /// <summary>检查此转换器是否支持指定的 .NET 类型。</summary>
        /// <param name="t">需要匹配的 .NET 类型。</param>
        /// <returns>可以处理此类型时返回 true。</returns>
        bool TypeMatch(Type t);

        /// <summary>从寄存器起始位置解码目标类型的值。</summary>
        /// <param name="buff">包含待解码数据的寄存器数组。</param>
        /// <param name="length">寄存器数量，字符串必须指定实际宽度。</param>
        /// <param name="endian">转换使用的数据顺序，默认小端。</param>
        /// <returns>解码得到的目标类型的值。</returns>
        object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian);

        /// <summary>将输入值转换为目标类型的值。</summary>
        /// <param name="val">要转换的原始值。</param>
        /// <returns>转换后的目标类型的值。</returns>
        object ConvertValue(object val);

        /// <summary>将目标类型的值编码到新的寄存器缓冲区。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="length">寄存器数量，字符串必须指定实际宽度。</param>
        /// <param name="endian">转换使用的数据顺序，默认小端。</param>
        /// <returns>可供写入的寄存器数组。</returns>
        ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian);

        /// <summary>查询每个值占用的寄存器数。</summary>
        /// <returns>固定宽度，返回零时由点位 Length 决定。</returns>
        ushort GetLength();
    }
}