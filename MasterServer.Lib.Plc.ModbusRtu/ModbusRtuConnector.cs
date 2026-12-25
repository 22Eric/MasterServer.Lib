using MasterServer.Lib.Plc.Modbus.Api;
using NModbus;
using NModbus.Serial;
using System;
using System.IO.Ports;
using System.Threading;

namespace MasterServer.Lib.Plc.ModbusRtu
{
    /// <summary>【高级】管理 Modbus RTU 会话。普通应用直接调用点位读写即可。</summary>
    public class ModbusRtuConnector : IModbusConnector
    {
        /// <summary>进程共享的连接器实例。</summary>
        public static ModbusRtuConnector Instance { get; } = new ModbusRtuConnector();
        private ModbusRtuConnector() { }

        private readonly ConnectionManager<ModbusRtuConnectInfo, IModbusMaster> _connections =
            new ConnectionManager<ModbusRtuConnectInfo, IModbusMaster>(
                c => (c.PortName, c.BaudRate, c.DataBits, c.Parity, c.StopBits, c.SlaveId), Open);

        /// <summary>查询现有连接状态，不主动建立连接。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        /// <returns>当前会话报告已连接时返回 true。</returns>
        public bool Connected(BaseModbusConnectInfo conn) =>
            conn is ModbusRtuConnectInfo rtu && _connections.Connected(rtu);
        /// <summary>【高级】建立或复用会话。普通读取推荐使用点位的 ReadResult。</summary>
        /// <param name="bconn">显式指定的匹配协议的设备连接。</param>
        /// <returns>由会话管理的共享客户端，请勿自行释放。</returns>
        public IModbusMaster Connect(BaseModbusConnectInfo bconn) => _connections.Connect((ModbusRtuConnectInfo)bconn);
        /// <summary>等待当前读写完成后断开指定连接，下次访问时可重新建立。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        public void Disconnect(BaseModbusConnectInfo conn) => ((ModbusRtuConnectInfo)conn).Disconnect();
        /// <summary>断开此连接器管理的所有会话，可能影响其他设备的读写。</summary>
        public void DisconnectAll() => _connections.DisconnectAll();

        internal static (Parity Parity, StopBits StopBits) Settings(ModbusRtuConnectInfo info) =>
            Settings(info, (field, error) => throw error);

        internal static (Parity Parity, StopBits StopBits) Settings(ModbusRtuConnectInfo info,
            Action<string, ArgumentException> report)
        {
            if (!byte.TryParse(info.SlaveId, out var slave) || slave < 1 || slave > 247)
                report(nameof(info.SlaveId), new ArgumentOutOfRangeException(nameof(info.SlaveId), "站号应为 1 至 247。"));
            if (string.IsNullOrWhiteSpace(info.PortName))
                report(nameof(info.PortName), new ArgumentException("需要串口名称。"));
            if (info.BaudRate <= 0)
                report(nameof(info.BaudRate), new ArgumentException("波特率必须为正数。"));
            if (info.DataBits < 5 || info.DataBits > 8)
                report(nameof(info.DataBits), new ArgumentException("数据位应为 5 至 8。"));
            var parity = Parity.None;
            if (!string.IsNullOrWhiteSpace(info.Parity) &&
                (!Enum.TryParse(info.Parity, true, out parity) || !Enum.IsDefined(typeof(Parity), parity)))
                report(nameof(info.Parity), new ArgumentException("无效的校验位。", nameof(info.Parity)));
            var bits = StopBits.One;
            if (string.Equals(info.StopBits, "One5", StringComparison.OrdinalIgnoreCase))
                bits = StopBits.OnePointFive;
            else if (!string.IsNullOrWhiteSpace(info.StopBits) &&
                (!Enum.TryParse(info.StopBits, true, out bits) || !Enum.IsDefined(typeof(StopBits), bits) || bits == StopBits.None))
                report(nameof(info.StopBits), new ArgumentException("无效的停止位。", nameof(info.StopBits)));
            return (parity, bits);
        }

        private static ConnectionHandle<IModbusMaster> Open(ModbusRtuConnectInfo info)
        {
            var settings = Settings(info);
            var port = new SerialPort(info.PortName, info.BaudRate, settings.Parity, info.DataBits, settings.StopBits);
            IModbusMaster master = null;
            int failed = 0;
            // Never close a port from its own callback or during a transfer.
            SerialErrorReceivedEventHandler onError = (sender, args) => Interlocked.Exchange(ref failed, 1);
            void Close()
            {
                port.ErrorReceived -= onError;
                try { master?.Dispose(); }
                finally { port.Dispose(); }
            }
            try
            {
                port.ErrorReceived += onError;
                port.Open();
                master = new ModbusFactory().CreateRtuMaster(new SerialPortAdapter(port));
                master.Transport.WriteTimeout = master.Transport.ReadTimeout = info.TimeoutMilliseconds;
                master.Transport.Retries = 0;
                return new ConnectionHandle<IModbusMaster>(master, () => Volatile.Read(ref failed) == 0 && port.IsOpen, Close);
            }
            catch
            {
                Close();
                throw;
            }
        }
    }
}
