using MasterServer.Lib.Plc.Modbus.Api;
using NModbus;
using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace MasterServer.Lib.Plc.Modbus
{
    /// <summary>【高级】管理 Modbus TCP 会话。普通应用直接调用点位读写即可。</summary>
    public class ModbusConnector : IModbusConnector
    {
        /// <summary>进程共享的连接器实例。</summary>
        public static ModbusConnector Instance { get; } = new ModbusConnector();
        private ModbusConnector() { }

        private readonly ConnectionManager<ModbusConnectInfo, IModbusMaster> _connections =
            new ConnectionManager<ModbusConnectInfo, IModbusMaster>(c => c.Port, Open);

        /// <summary>查询现有连接状态，不主动建立连接。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        /// <returns>当前会话报告已连接时返回 true。</returns>
        public bool Connected(BaseModbusConnectInfo conn) =>
            conn is ModbusConnectInfo tcp && _connections.Connected(tcp);
        /// <summary>【高级】建立或复用会话。普通读取推荐使用点位的 ReadResult。</summary>
        /// <param name="bconn">显式指定的匹配协议的设备连接。</param>
        /// <returns>由会话管理的共享客户端，请勿自行释放。</returns>
        public IModbusMaster Connect(BaseModbusConnectInfo bconn) => _connections.Connect((ModbusConnectInfo)bconn);
        /// <summary>等待当前读写完成后断开指定连接，下次访问时可重新建立。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        public void Disconnect(BaseModbusConnectInfo conn) => ((ModbusConnectInfo)conn).Disconnect();
        /// <summary>断开此连接器管理的所有会话，可能影响其他设备的读写。</summary>
        public void DisconnectAll() => _connections.DisconnectAll();

        private static ConnectionHandle<IModbusMaster> Open(ModbusConnectInfo info)
        {
            var address = IPAddress.Parse(info.Address);
            int timeout = info.TimeoutMilliseconds;
            var tcp = new TcpClient(address.AddressFamily);
            IModbusMaster master = null;
            void Close()
            {
                try { master?.Dispose(); }
                finally { tcp.Dispose(); }
            }
            try
            {
                tcp.SendTimeout = tcp.ReceiveTimeout = timeout;
                var connect = tcp.ConnectAsync(address, info.Port);
                if (!connect.IsCompleted && Task.WhenAny(connect, Task.Delay(timeout)).GetAwaiter().GetResult() != connect)
                {
                    _ = connect.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    throw new TimeoutException("Modbus TCP 连接超时。");
                }
                connect.GetAwaiter().GetResult();
                master = new ModbusFactory().CreateMaster(tcp);
                master.Transport.ReadTimeout = master.Transport.WriteTimeout = timeout;
                master.Transport.Retries = 0;
                return new ConnectionHandle<IModbusMaster>(master, () => tcp.Connected &&
                    !(tcp.Client.Poll(0, SelectMode.SelectRead) && tcp.Available == 0), Close);
            }
            catch
            {
                Close();
                throw;
            }
        }
    }
}
