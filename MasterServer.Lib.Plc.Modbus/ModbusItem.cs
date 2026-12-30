using MasterServer.Lib.Logging;
using MasterServer.Lib.Plc.Modbus.Api;
using MasterServer.Lib.Plc.Modbus.DataConvert;
using Microsoft.Extensions.Logging;
using System;

namespace MasterServer.Lib.Plc.Modbus
{
    /// <summary>Modbus 单点。同步读取推荐使用 ReadResult。</summary>
    /// <typeparam name="T">点位数据的类型。</typeparam>
    public class ModbusItem<T> : DataItem<T>
    {
        private readonly ILogger logger = LogProvider.CreateLogger(typeof(ModbusItem<T>));

        internal override void ValidateAddress(PlcValidation checks, string path)
        {
            ModbusTransfer.ValidateRange<T>(checks, path, Addr, 1, Length);
        }

        /// <summary>【高级】驱动要求的连接类型。基类默认不限制类型。</summary>
        protected override Type ConnectionType => typeof(BaseModbusConnectInfo);

        internal override PollRange CreatePollRange() => GetType() == typeof(ModbusItem<T>)
            ? ModbusTransfer.CreateRange<T>((BaseModbusConnectInfo)ResolveConnection(), Addr, 1) : null;

        // 保留同步 Read 的旧返回约定。轮询和 TryRead 使用能区分失败的读取路径。
        /// <summary>【兼容】同步读取单点，通信失败时可能返回类型默认值。推荐使用 <see cref="DataItem{T}.ReadResult(ConnectInfo)"/> 区分成功与失败。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>读取值，请勿仅凭返回值判断通信状态。</returns>
        public override T Read(ConnectInfo connection)
        {
            try { return ReadChecked(connection); }
            catch (Exception ex)
            {
                PlcLog.Failure(logger, ex, "Modbus 点位读取", connection?.Id, Name, Addr);
                return default(T);
            }
        }

        /// <summary>【高级】执行一次读取。驱动失败时应抛出异常，供 ReadResult、TryRead 和轮询识别。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>本次成功读取的值。</returns>
        protected override T ReadChecked(ConnectInfo connection)
        {
            var conn = (BaseModbusConnectInfo)connection;
            var converter = DataConvertFactory.Instance.GetDataConverter(typeof(T))
                ?? throw new NotSupportedException($"不支持的数据类型 {typeof(T)}");
            ushort width = converter.GetLength();
            if (width == 0) width = Length;
            if (!ModbusTransfer.TryRange(Addr, 1, width, out var start))
                throw new ArgumentOutOfRangeException(nameof(Addr), "Modbus 读取范围无效。");

            byte slave = byte.Parse(conn.SlaveId);
            return conn.Session.Execute(() =>
            {
                var master = ModbusTransfer.Connect(conn);
                if (typeof(T) == typeof(bool))
                {
                    var coils = ModbusTransfer.Read<bool>(slave, start, 1, 1, master.ReadCoils);
                    return CacheRead((T)(object)coils[0], conn);
                }
                var words = ModbusTransfer.Read<ushort>(slave, start, width, 100, master.ReadHoldingRegisters);
                return CacheRead((T)converter.ConvertValue(converter.GetValue(words, width, conn.Endian)), conn);
            });
        }

        /// <summary>将指定值写入设备。写入后如需确认，请重新读取。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <param name="value">要写入的值。</param>
        /// <returns>驱动报告写入成功时返回 true。</returns>
        public override bool Write(ConnectInfo connection, T value)
        {
            try
            {
                var conn = (BaseModbusConnectInfo)connection;
                var converter = DataConvertFactory.Instance.GetDataConverter(typeof(T));
                if (converter == null) return false;
                ushort width = converter.GetLength();
                if (width == 0) width = Length;
                if (!ModbusTransfer.TryRange(Addr, 1, width, out var start)) return false;

                byte slave = byte.Parse(conn.SlaveId);
                var words = converter.GetBuff(value, width, conn.Endian);
                if (words == null || words.Length != width) return false;
                return conn.Session.Execute(() =>
                {
                    var master = ModbusTransfer.Connect(conn);
                    if (typeof(T) == typeof(bool))
                        master.WriteSingleCoil(slave, start, words[0] != 0);
                    else
                        ModbusTransfer.Write(slave, start, words, 100, master.WriteMultipleRegisters);
                    CommitWrite(value, new CacheUpdate(conn), this, updateCache: false);
                    return true;
                });
            }
            catch (Exception ex)
            {
                PlcLog.Failure(logger, ex, "Modbus 点位写入", connection?.Id, Name, Addr);
                return false;
            }
        }
    }
}
