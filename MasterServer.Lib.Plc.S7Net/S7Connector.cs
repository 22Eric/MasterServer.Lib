using System;
using System.Threading;
using S7Client = S7.Net.Plc;

namespace MasterServer.Lib.Plc.S7Net
{
    /// <summary>【高级】管理西门子 S7 会话。普通应用直接调用点位读写即可。</summary>
    public class S7Connector
    {
        /// <summary>进程共享的连接器实例。</summary>
        public static S7Connector Instance { get; } = new S7Connector();
        private S7Connector() { }

        private readonly ConnectionManager<S7ConnectInfo, S7Client> _connections =
            new ConnectionManager<S7ConnectInfo, S7Client>(
                c => (c.CpuType, c.Port, c.Rack, c.Slot), Open);

        private static ConnectionHandle<S7Client> Open(S7ConnectInfo info)
        {
            var plc = new S7Client(info.CpuType, info.Address, info.Port, info.Rack, info.Slot);
            try
            {
                plc.ReadTimeout = plc.WriteTimeout = info.TimeoutMilliseconds;
                using (var timeout = new CancellationTokenSource(info.TimeoutMilliseconds))
                    ConnectionSession.OpenSynchronously(() => plc.OpenAsync(timeout.Token));
                return new ConnectionHandle<S7Client>(plc, () => plc.IsConnected, plc.Close);
            }
            catch
            {
                plc.Close();
                throw;
            }
        }

        /// <summary>查询现有连接状态，不主动建立连接。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        /// <returns>当前会话报告已连接时返回 true。</returns>
        public bool Connected(S7ConnectInfo conn) => _connections.Connected(conn);
        /// <summary>【高级】建立或复用会话。普通读取推荐使用点位的 ReadResult。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        /// <returns>由会话管理的共享客户端，请勿自行释放。</returns>
        public S7Client Connect(S7ConnectInfo conn) => _connections.Connect(conn);
        internal T Execute<T>(S7ConnectInfo conn, Func<S7Client, T> operation) =>
            _connections.Execute(conn, operation);
        /// <summary>等待当前读写完成后断开指定连接，下次访问时可重新建立。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        public void Disconnect(S7ConnectInfo conn) => conn.Disconnect();
        /// <summary>断开此连接器管理的所有会话，可能影响其他设备的读写。</summary>
        public void DisconnectAll() => _connections.DisconnectAll();
    }
}
