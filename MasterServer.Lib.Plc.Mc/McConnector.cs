using McpXLib;
using System;
using System.ComponentModel;

namespace MasterServer.Lib.Plc.Mc
{
    public class McConnector
    {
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

        public bool Connected(ConnectInfo conn) => conn is McConnectInfo mc && _connections.Connected(mc);

        /// <summary>建立或复用配置持有的会话。连接失败时抛出异常，设备响应需通过读操作确认。</summary>
        public void EnsureConnected(ConnectInfo conn) => _connections.Connect(Require(conn));

        /// <summary>兼容旧代码。客户端由会话管理，请勿单独释放。新代码建议使用 EnsureConnected。</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public McpX Connect(ConnectInfo conn) => _connections.Connect(Require(conn));
        internal T Execute<T>(ConnectInfo conn, Func<McpX, T> operation) =>
            _connections.Execute(Require(conn), operation);
        public void Disconnect(ConnectInfo conn) => Require(conn).Disconnect();
        public void DisconnectAll() => _connections.DisconnectAll();
    }
}
