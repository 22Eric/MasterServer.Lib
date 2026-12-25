using MasterServer.Lib.Plc.Modbus.Api;
using MasterServer.Lib.Plc.Modbus.DataConvert;
using System;

namespace MasterServer.Lib.Plc.Modbus
{
    /// <summary>Modbus 连续数组，长度取自 DataItems 的元素数。</summary>
    /// <typeparam name="T">数组元素的类型。</typeparam>
    public class ModbusArray<T> : ArrayNode<T> where T : struct
    {
        internal override void ValidateAddress(PlcValidation checks, string path)
        {
            ModbusTransfer.ValidateRange<T>(checks, path, Addr, Length, 0);
        }

        /// <summary>【高级】驱动要求的连接类型。基类默认不限制类型。</summary>
        protected override Type ConnectionType => typeof(BaseModbusConnectInfo);

        /// <summary>【兼容】同步读取数组，通信失败时会抛出异常。推荐使用 <see cref="ArrayNode{T}.ReadResult(ConnectInfo)"/> 区分成功与失败。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>读取值，请勿仅凭返回值判断通信状态。</returns>
        public override T[] Read(ConnectInfo connection)
        {
            var conn = (BaseModbusConnectInfo)connection;
            var converter = DataConvertFactory.Instance.GetDataConverter(typeof(T))
                ?? throw new NotSupportedException($"不支持的数据类型 {typeof(T)}");
            int length = Length;
            ushort width = converter.GetLength();
            if (!ModbusTransfer.TryRange(Addr, length, width, out var start))
                throw new ArgumentOutOfRangeException(nameof(Addr), "Modbus 数组读取范围无效。");

            byte slave = byte.Parse(conn.SlaveId);
            return conn.Session.Execute(() =>
            {
                var master = ModbusTransfer.Connect(conn);
                if (typeof(T) == typeof(bool))
                    return CacheRead((T[])(object)ModbusTransfer.Read<bool>(slave, start, length, 2000, master.ReadCoils));

                var words = ModbusTransfer.Read<ushort>(slave, start, length * width, 100, master.ReadHoldingRegisters);
                var values = new T[length];
                var buffer = new ushort[width];
                for (int i = 0; i < length; i++)
                {
                    Array.Copy(words, i * width, buffer, 0, width);
                    values[i] = (T)converter.GetValue(buffer, width, conn.Endian);
                }
                return CacheRead(values);
            });
        }

        /// <summary>将从起始位置开始的连续数据写入设备。绑定或通信错误可能抛出异常。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <param name="data">从起始位置连续写入的数据，数量应在 1 到数组长度之间。</param>
        /// <returns>驱动报告写入成功时返回 true。</returns>
        public override bool Write(ConnectInfo connection, T[] data)
        {
            if (!CanWrite(data)) return false;
            var conn = (BaseModbusConnectInfo)connection;
            var converter = DataConvertFactory.Instance.GetDataConverter(typeof(T));
            if (converter == null) return false;

            ushort width = converter.GetLength();
            if (!ModbusTransfer.TryRange(Addr, data.Length, width, out var start)) return false;
            byte slave = byte.Parse(conn.SlaveId);
            if (typeof(T) == typeof(bool))
            {
                return conn.Session.Execute(() =>
                {
                    ModbusTransfer.Write(slave, start, (bool[])(object)data, 1968,
                        ModbusTransfer.Connect(conn).WriteMultipleCoils);
                    return true;
                });
            }
            var words = new ushort[data.Length * width];
            for (int i = 0; i < data.Length; i++)
            {
                var buffer = converter.GetBuff(data[i], width, conn.Endian);
                if (buffer == null || buffer.Length != width) return false;
                Array.Copy(buffer, 0, words, i * width, width);
            }
            return conn.Session.Execute(() =>
            {
                ModbusTransfer.Write(slave, start, words, 100, ModbusTransfer.Connect(conn).WriteMultipleRegisters);
                return true;
            });
        }
    }
}
