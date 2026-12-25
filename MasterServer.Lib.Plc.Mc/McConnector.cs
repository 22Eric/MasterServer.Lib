using McpXLib;
using System;
using System.ComponentModel;

namespace MasterServer.Lib.Plc.Mc
{
    /// <summary>【高级】管理三菱 MC 会话。普通应用直接调用点位读写即可。</summary>
    public class McConnector
    {
        /// <summary>进程共享的连接器实例。</summary>
        public static McConnector Instance { get; } = new McConnector();
        private McConnector() { }

        private readonly ConnectionManager<McConnectInfo, McpX> _connections =
            new ConnectionManager<McConnectInfo, McpX>(
                c => (c.Port, c.Password, c.IsAscii, c.IsUdp, c.RequestFrame), Open);

        private static ConnectionHandle<McpX> Open(McConnectInfo info)
        {
            var client = new McpX(info.Address, info.Port, info.Password, info.IsAscii, info.IsUdp,
                info.ResolveRequestFrame(), info.ResolveTimeoutMilliseconds(),
                processorSeries: McpXLib.Enums.ProcessorSeries.Q, useMultiBlockAccess: false);
            // McpX has no live transport probe. An I/O failure invalidates the handle.
            return new ConnectionHandle<McpX>(client, () => true, client.Dispose);
        }

        private static McConnectInfo Require(ConnectInfo info) => info as McConnectInfo
            ?? throw new InvalidOperationException("连接信息必须是 McConnectInfo 类型");

        /// <summary>查询现有连接状态，不主动建立连接。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        /// <returns>当前会话报告已连接时返回 true。</returns>
        public bool Connected(ConnectInfo conn) => conn is McConnectInfo mc && _connections.Connected(mc);

        /// <summary>【推荐】建立或复用 MC 会话，不向调用方暴露底层客户端。普通读写会自动建立连接。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        public void EnsureConnected(ConnectInfo conn) => _connections.Connect(Require(conn));

        /// <summary>【兼容】取得会话管理的 McpX 客户端，请勿自行释放。仅需建立连接时请使用 EnsureConnected。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        /// <returns>当前连接的共享客户端。</returns>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public McpX Connect(ConnectInfo conn) => _connections.Connect(Require(conn));
        internal T Execute<T>(ConnectInfo conn, Func<McpX, T> operation) =>
            _connections.Execute(Require(conn), operation);
        /// <summary>等待当前读写完成后断开指定连接，下次访问时可重新建立。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        public void Disconnect(ConnectInfo conn) => Require(conn).Disconnect();
        /// <summary>断开此连接器管理的所有会话，可能影响其他设备的读写。</summary>
        public void DisconnectAll() => _connections.DisconnectAll();
    }
}
