using MasterServer.Lib.Plc.Modbus.Api;
using MasterServer.Lib.Plc.Modbus.DataConvert;
using NModbus;
using System;
using System.IO;

namespace MasterServer.Lib.Plc.Modbus
{
    // TCP 与 RTU 共用。校验完整区间后才允许连接，不能等到第二个分块才发现越界。
    internal static class ModbusTransfer
    {
        private const int RegistersPerRead = 100;
        private const int CoilsPerRead = 2000;

        internal static PollRange CreateRange<T>(BaseModbusConnectInfo conn, string address, int count)
        {
            if (!conn.AutoGroupPolling || !byte.TryParse(conn.SlaveId, out byte slave)) return null;

            // 自定义转换器和不定长字符串保留单独的读取契约。
            var type = typeof(T);
            if (type != typeof(bool) && type != typeof(short) && type != typeof(ushort) &&
                type != typeof(int) && type != typeof(float) && type != typeof(double)) return null;
            var converter = DataConvertFactory.Instance.GetDataConverter(type);
            ushort width = converter.GetLength();
            if (!TryRange(address, count, width, out ushort start)) return null;
            int limit = type == typeof(bool) ? conn.GroupLength(CoilsPerRead) : conn.GroupLength(RegistersPerRead) / width;
            if (count > limit) return null;
            return new PollRange(conn, (type, slave, conn.Endian), start, width, count, limit,
                length => conn.Session.Execute(() => ReadValues<T>(conn, slave, start, length, width, converter)));
        }

        internal static T[] ReadValues<T>(BaseModbusConnectInfo conn, byte slave, ushort start, int length,
            ushort width, IDataConverter converter)
        {
            var master = Connect(conn);
            if (typeof(T) == typeof(bool))
                return (T[])(object)Read<bool>(slave, start, length, CoilsPerRead, master.ReadCoils);

            var words = Read<ushort>(slave, start, length * width, RegistersPerRead, master.ReadHoldingRegisters);
            var values = new T[length];
            var buffer = new ushort[width];
            for (int i = 0; i < length; i++)
            {
                Array.Copy(words, i * width, buffer, 0, width);
                values[i] = (T)converter.GetValue(buffer, width, conn.Endian);
            }
            return values;
        }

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
