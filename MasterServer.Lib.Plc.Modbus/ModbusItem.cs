using MasterServer.Lib.Logging;
using MasterServer.Lib.Plc.Modbus.Api;
using MasterServer.Lib.Plc.Modbus.DataConvert;
using Microsoft.Extensions.Logging;
using System;

namespace MasterServer.Lib.Plc.Modbus
{
    public class ModbusItem<T> : DataItem<T>
    {
        private readonly ILogger logger = LogProvider.CreateLogger(typeof(ModbusItem<T>));

        internal override void ValidateAddress(PlcValidation checks, string path)
        {
            ModbusTransfer.ValidateRange<T>(checks, path, Addr, 1, Length);
        }

        protected override Type ConnectionType => typeof(BaseModbusConnectInfo);

        // 保留同步 Read 的旧返回约定。轮询和 TryRead 使用能区分失败的读取路径。
        public override T Read(ConnectInfo connection)
        {
            try { return ReadChecked(connection); }
            catch (Exception ex)
            {
                PlcLog.Failure(logger, ex, "Modbus 点位读取", connection?.Id, Name, Addr);
                return default(T);
            }
        }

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
                    return CacheRead((T)(object)coils[0]);
                }
                var words = ModbusTransfer.Read<ushort>(slave, start, width, 100, master.ReadHoldingRegisters);
                return CacheRead((T)converter.ConvertValue(converter.GetValue(words, width, conn.Endian)));
            });
        }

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
