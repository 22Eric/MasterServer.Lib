using MasterServer.Lib.Plc.Modbus.Api;
using NModbus;
using System;
using System.IO;

namespace MasterServer.Lib.Plc.Modbus
{
    // TCP 与 RTU 共用。校验完整区间后才允许连接，不能等到第二个分块才发现越界。
    internal static class ModbusTransfer
    {
        internal static void ValidateRange<T>(PlcValidation checks, string path, string address, int count, ushort length)
        {
            var converter = DataConvert.DataConvertFactory.Instance.GetDataConverter(typeof(T));
            if (converter == null)
            {
                checks.Add(path, $"不支持的 Modbus 数据类型 {typeof(T).Name}。");
                return;
            }
            ushort width = converter.GetLength();
            if (width == 0) width = length;
            if (width == 0) checks.Add(path + ".Length", "寄存器长度必须大于零。");
            else if (!TryRange(address, count, width, out _))
                checks.Add(path + ".Addr", "起始地址及完整读取范围必须在 0 至 65535 内。");
        }

        public static bool TryRange(string address, int count, int width, out ushort start)
        {
            return ushort.TryParse(address, out start) && count > 0 && width > 0 &&
                (long)count * width <= 65536 - start;
        }

        public static IModbusMaster Connect(BaseModbusConnectInfo connection)
        {
            var connector = ModbusConnectorFactory.GetConnector(connection);
            var master = connector.Connect(connection);
            if (master == null || !connector.Connected(connection))
                throw new IOException($"Modbus 连接失败: {connection.Id}");
            return master;
        }

        public static T[] Read<T>(byte slave, ushort start, int length, int blockSize,
            Func<byte, ushort, ushort, T[]> read)
        {
            var buffer = new T[length];
            for (int offset = 0; offset < length; offset += blockSize)
            {
                int count = Math.Min(blockSize, length - offset);
                var block = read(slave, checked((ushort)(start + offset)), (ushort)count);
                if (block == null || block.Length != count)
                    throw new InvalidDataException($"Modbus 响应长度错误，预期 {count}，实际 {block?.Length}。");
                Array.Copy(block, 0, buffer, offset, count);
            }
            return buffer;
        }

        public static void Write<T>(byte slave, ushort start, T[] data, int blockSize,
            Action<byte, ushort, T[]> write)
        {
            for (int offset = 0; offset < data.Length; offset += blockSize)
            {
                int count = Math.Min(blockSize, data.Length - offset);
                var block = new T[count];
                Array.Copy(data, offset, block, 0, count);
                write(slave, checked((ushort)(start + offset)), block);
            }
        }
    }
}
