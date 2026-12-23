using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    public interface IDataConverter
    {
        /// <summary>
        /// 类型符合
        /// </summary>
        /// <param name="t"></param>
        /// <returns></returns>
        bool TypeMatch(Type t);

        /// <summary>
        /// 获取值
        /// </summary>
        /// <param name="buff">数据缓冲区</param>
        /// <param name="length">数据长度</param>
        /// <param name="endian">字节序</param>
        /// <returns></returns>
        object GetValue(ushort[] buff, int? length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian);

        /// <summary>
        /// 转换取值
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="val"></param>
        /// <returns></returns>
        object ConvertValue(object val);

        /// <summary>
        /// 把值转换为待写入的buff
        /// </summary>
        /// <param name="obj">待转换的对象</param>
        /// <param name="length">数据长度</param>
        /// <param name="endian">字节序</param>
        /// <returns></returns>
        ushort[] GetBuff(object obj, int length, Api.ModbusEndian endian = Api.ModbusEndian.LittleEndian);

        /// <summary>
        /// 获取每个数组占用几位寄存器
        /// </summary>
        /// <returns></returns>
        ushort GetLength();
    }
}